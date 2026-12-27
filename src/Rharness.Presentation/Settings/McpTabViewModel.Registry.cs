using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Публичный реестр (features 4.34): <c>mcp/registry</c> страницами по 30 (поиск — <c>search</c>, следующая страница — курсор),
/// установка — <c>mcp/add</c> по <c>registryId</c> + <c>registryVersion</c>: спецификацию собирает супервизор; значения, которые
/// ждёт пакет или удалённый сервер, — форма (<see cref="McpSecretFormViewModel"/>). Имя сервера — последний сегмент id.
/// </summary>
public sealed partial class McpTabViewModel
{
    /// <summary>Новый поиск: список заново с первой страницы; пустой запрос — популярное.</summary>
    public async Task SearchRegistryAsync()
    {
        _nextCursor = null;
        Registry.Clear();
        await LoadRegistryAsync(more: false).ConfigureAwait(false);
    }

    /// <summary>Страница реестра: первая (заменяет) или следующая (добавляет); ошибка — в статус реестра, не вкладки.</summary>
    private async Task LoadRegistryAsync(bool more)
    {
        IsRegistryBusy = true;
        var query = Search.Trim();
        try
        {
            var page = await _client.Mcp.RegistryAsync(query.Length > 0 ? query : null, more ? _nextCursor : null).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                foreach (var entry in page.Entries)
                {
                    Registry.Add(new McpRegistryItemViewModel(entry, InstallCommand));
                }

                _nextCursor = page.NextCursor;
                IsRegistryLoaded = true;
                RegistryStatusText = Registry.Count == 0
                    ? "Ничего не нашлось" + (query.Length > 0 ? $" по запросу «{query}»" : string.Empty)
                    : "Найдено: " + Formatting.Count(Registry.Count, "сервер", "сервера", "серверов") + (query.Length > 0 ? $" по запросу «{query}»" : " · популярное");
                UpdateInstalled();
                RaiseChanged(nameof(HasMore));
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() =>
            {
                IsRegistryLoaded = true;
                RegistryStatusText = "Реестр недоступен: " + ErrorText.Describe(e);
                RaiseChanged(nameof(HasMore));
            });
        }
        finally
        {
            _dispatcher.Post(() => IsRegistryBusy = false);
        }
    }

    /// <summary>«Установить»: форме нужны значения — открываем; иначе сразу <c>mcp/add</c>.</summary>
    public async Task InstallAsync(McpRegistryItemViewModel item)
    {
        if (item.IsInstalled || item.IsInstalling)
        {
            return;
        }

        item.Error = null;
        if (McpSecretPrompt.From(item.Entry) is { } prompt)
        {
            SecretForm = new McpSecretFormViewModel(item, prompt, ConfirmInstallAsync, () => SecretForm = null, _dispatcher);
            return;
        }

        await AddFromRegistryAsync(item, null, null).ConfigureAwait(false);
    }

    /// <summary>Подтверждение формы: значения — в <c>env</c>/<c>headers</c>, ошибка канала — текстом в форме.</summary>
    private async Task ConfirmInstallAsync(McpSecretFormViewModel form)
    {
        form.ClearError();
        var (env, headers) = form.Values();
        await AddFromRegistryAsync(form.Item, env, headers).ConfigureAwait(false);
    }

    private async Task AddFromRegistryAsync(McpRegistryItemViewModel item, Dictionary<string, string>? env, Dictionary<string, string>? headers)
    {
        item.IsInstalling = true;
        try
        {
            var info = await _client.Mcp.AddAsync(new McpAddParams(item.ServerName, RegistryId: item.Id, RegistryVersion: item.Version, Env: env, Headers: headers)).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                Upsert(info);
                item.IsInstalled = true;
                SecretForm = null;
                RaiseChanged();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() =>
            {
                if (SecretForm?.Item == item)
                {
                    SecretForm.Fail(e);
                }
                else
                {
                    item.Error = ErrorText.Describe(e);
                }
            });
        }
        finally
        {
            _dispatcher.Post(() => item.IsInstalling = false);
        }
    }

    /// <summary>Какие строки реестра уже наши — по имени сервера (последний сегмент id).</summary>
    private void UpdateInstalled()
    {
        var names = Servers.Select(server => server.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var item in Registry)
        {
            item.IsInstalled = names.Contains(item.ServerName);
        }
    }
}
