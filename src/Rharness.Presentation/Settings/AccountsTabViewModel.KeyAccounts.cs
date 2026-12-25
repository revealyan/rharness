using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// R0.8a — именованные аккаунты по ключу и база харнеса: форма (<see cref="Editor"/>: новый аккаунт / правка),
/// удаление, модели провайдера (features 4.1–4.4, 4.9–4.13), «в базу» и выбор модели (4.6). База хранится на
/// супервизоре (<c>defaults/get|set</c>); здесь — кэш по харнесам и отметки <see cref="AccountItemViewModel.IsDefault"/>.
/// Ошибки канала — текстом: в форме, в статусе моделей, во вкладке.
/// </summary>
public sealed partial class AccountsTabViewModel
{
    private readonly Dictionary<string, HarnessDefault> _defaults = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Установленные харнесы после Refresh/Detect — для карточек, добавленных после (Upsert).</summary>
    private HashSet<string> _installed = [];

    private AccountEditorViewModel? _editor;

    /// <summary>Форма нового аккаунта или правки; null — закрыта.</summary>
    public AccountEditorViewModel? Editor
    {
        get => _editor;
        private set
        {
            if (Set(ref _editor, value))
            {
                OnPropertyChanged(nameof(IsEditing));
            }
        }
    }

    public bool IsEditing => Editor is not null;

    /// <summary>Супервизор умеет аккаунты по ключу (capability <c>accounts.apiKey</c>); иначе кнопку не показываем.</summary>
    public bool SupportsKeyAccounts => _client.Supervisor?.Capabilities.Contains("accounts.apiKey") == true;

    /// <summary>«База для claude: Мой Z.ai · glm-4.6» · «База для claude: Мой Z.ai» · «База для claude не задана».</summary>
    public string DefaultsText
    {
        get
        {
            var harness = Catalog.FirstOrDefault()?.Name;
            if (harness is null)
            {
                return string.Empty;
            }

            if (!_defaults.TryGetValue(harness, out var defaults) || defaults.AccountId is not { } accountId)
            {
                return $"База для {harness} не задана";
            }

            var name = Accounts.FirstOrDefault(item => item.Id == accountId)?.Name ?? accountId;
            return $"База для {harness}: {name}" + (defaults.Model is { } model ? " · " + model : string.Empty);
        }
    }

    public RharnessCommand NewAccountCommand { get; }

    /// <summary>Правка: имя, base URL, замена ключа.</summary>
    public Task EditAsync(AccountItemViewModel item)
    {
        Editor = new AccountEditorViewModel(item, UpdateAsync, CloseEditor, _dispatcher);
        return Task.CompletedTask;
    }

    /// <summary>Новый аккаунт: <c>accounts/create</c>; в списке — сразу, «готово» пересчитывается.</summary>
    public async Task CreateAsync(AccountEditorViewModel editor)
    {
        editor.ClearError();
        var harness = Catalog.FirstOrDefault()?.Name ?? "claude";
        try
        {
            var created = await _client.Accounts.CreateAsync(
                new AccountsCreateParams(editor.Name.Trim(), harness, AccountKind.ApiKey, editor.SelectedProvider, editor.ApiKey.Trim(), Blank(editor.BaseUrl))).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                Upsert(created.Account);
                CloseEditor();
                RaiseChanged();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => editor.Fail(e));
        }
    }

    public async Task UpdateAsync(AccountEditorViewModel editor)
    {
        editor.ClearError();
        try
        {
            var updated = await _client.Accounts.UpdateAsync(
                new AccountsUpdateParams(editor.ExistingId!, Name: editor.Name.Trim(), BaseUrl: editor.BaseUrl.Trim(), ApiKey: Blank(editor.ApiKey))).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                Upsert(updated.Account);
                CloseEditor();
                RaiseChanged();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => editor.Fail(e));
        }
    }

    /// <summary><c>accounts/delete</c>: карточка уходит; если аккаунт был базой — база сброшена (супервизор) и подпись тоже.</summary>
    public async Task DeleteAsync(AccountItemViewModel item)
    {
        try
        {
            await _client.Accounts.DeleteAsync(item.Id).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                Accounts.Remove(item);
                if (_defaults.TryGetValue(item.Harness, out var defaults) && defaults.AccountId == item.Id)
                {
                    _defaults.Remove(item.Harness);
                }

                UpdateDefaultMarks();
                RaiseChanged();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
        }
    }

    /// <summary><c>accounts/models</c>: список в карточку; ошибка — в статус моделей (401 → «протух» покажет следующая «Проверить»).</summary>
    public async Task LoadModelsAsync(AccountItemViewModel item, bool refresh)
    {
        _dispatcher.Post(() => item.Models.IsLoading = true);
        try
        {
            var models = await _client.Accounts.ModelsAsync(item.Id, refresh).ConfigureAwait(false);
            _dispatcher.Post(() => item.Apply(models));
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => item.Models.Fail(e));
        }
        finally
        {
            _dispatcher.Post(() => item.Models.IsLoading = false);
        }
    }

    /// <summary>База харнеса: аккаунт + модель (явная, выбранная в списке или прежняя база этого же аккаунта).</summary>
    public async Task SetDefaultAsync(AccountItemViewModel item, string? modelId)
    {
        Error = null;
        modelId ??= item.Models.SelectedId ?? (_defaults.TryGetValue(item.Harness, out var current) && current.AccountId == item.Id ? current.Model : null);
        try
        {
            var saved = await _client.Defaults.SetAsync(new HarnessDefault(item.Harness, item.Id, modelId)).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                _defaults[item.Harness] = saved;
                UpdateDefaultMarks();
                RaiseChanged();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
        }
    }

    public Task SelectModelAsync(AccountItemViewModel item, ModelItemViewModel model) => SetDefaultAsync(item, model.Id);

    /// <summary>База по харнесам каталога; старый супервизор без <c>defaults/*</c> — без базы, не ошибка.</summary>
    private async Task LoadDefaultsAsync(IReadOnlyList<CatalogEntry> catalog)
    {
        foreach (var entry in catalog)
        {
            try
            {
                _defaults[entry.Name] = await _client.Defaults.GetAsync(entry.Name).ConfigureAwait(false);
            }
            catch (Exception e) when (e is RpcException or InvalidOperationException)
            {
                // NOT_SUPPORTED / неизвестный харнес — база не задана
            }
        }

        _dispatcher.Post(() =>
        {
            UpdateDefaultMarks();
            OnPropertyChanged(nameof(DefaultsText));
        });
    }

    private void UpdateDefaultMarks()
    {
        foreach (var item in Accounts)
        {
            var isDefault = _defaults.TryGetValue(item.Harness, out var defaults) && defaults.AccountId == item.Id;
            item.IsDefault = isDefault;
            item.Models.SelectedId = isDefault ? _defaults[item.Harness].Model : null;
        }

        OnPropertyChanged(nameof(DefaultsText));
    }

    private void Upsert(AccountInfo info)
    {
        var item = Accounts.FirstOrDefault(candidate => candidate.Id == info.Id);
        if (item is null)
        {
            item = new AccountItemViewModel(info, this);
            Accounts.Add(item);
        }
        else
        {
            item.Apply(info);
        }

        item.HarnessInstalled = item.HarnessInstalled || IsInstalled(item.Harness);
        UpdateDefaultMarks();
    }

    private bool IsInstalled(string harness) => _installed.Contains(harness);

    private void CloseEditor() => Editor = null;

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
