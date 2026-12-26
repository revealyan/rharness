using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// «Мои серверы» (features 4.32): <c>mcp/list</c> слиянием (новые карточки, обновление известных, уход исчезнувших);
/// вкл/выкл — <c>mcp/toggle</c>; «Изменить» — форма, <c>mcp/update</c> (только имя, если спека не менялась, — иначе секреты
/// целиком); «Удалить» — <c>mcp/remove</c>; «Добавить вручную» — <c>mcp/add</c> с готовой спекой.
/// </summary>
public sealed partial class McpTabViewModel
{
    private void ApplyServers(IReadOnlyList<McpServerInfo> servers)
    {
        foreach (var gone in Servers.Where(item => servers.All(info => info.Id != item.Id)).ToList())
        {
            Servers.Remove(gone);
        }

        foreach (var info in servers)
        {
            Upsert(info);
        }

        UpdateInstalled();
        RaiseChanged(nameof(HasServers));
    }

    private void Upsert(McpServerInfo info)
    {
        var item = Servers.FirstOrDefault(candidate => candidate.Id == info.Id);
        if (item is null)
        {
            Servers.Add(new McpServerItemViewModel(info, this));
        }
        else
        {
            item.Apply(info);
        }

        RaiseChanged(nameof(HasServers));
    }

    /// <summary>Вкл/выкл: включённые попадают в <c>--mcp-config</c> новых сессий; ошибка — текстом во вкладке.</summary>
    public async Task ToggleAsync(McpServerItemViewModel item)
    {
        item.IsBusy = true;
        try
        {
            var info = await _client.Mcp.ToggleAsync(item.Id, !item.IsEnabled).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                item.Apply(info);
                RaiseChanged();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
        }
        finally
        {
            _dispatcher.Post(() => item.IsBusy = false);
        }
    }

    public Task EditAsync(McpServerItemViewModel item)
    {
        Editor = new McpEditorViewModel(item, UpdateServerAsync, CloseEditor, _dispatcher);
        return Task.CompletedTask;
    }

    /// <summary>Новый сервер вручную (<c>source: manual</c>); ошибка канала — текстом в форме.</summary>
    public async Task CreateServerAsync(McpEditorViewModel editor)
    {
        editor.ClearError();
        try
        {
            var info = await _client.Mcp.AddAsync(new McpAddParams(editor.Name.Trim(), Spec: editor.BuildSpec())).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                Upsert(info);
                CloseEditor();
                UpdateInstalled();
                RaiseChanged();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => editor.Fail(e));
        }
    }

    /// <summary>Правка: спека не менялась — только имя (секреты целы); менялась — спека целиком, значения заново.</summary>
    public async Task UpdateServerAsync(McpEditorViewModel editor)
    {
        editor.ClearError();
        var name = editor.Name.Trim();
        try
        {
            var info = editor.IsSpecChanged
                ? await _client.Mcp.UpdateAsync(editor.ExistingId!, name, editor.BuildSpec()).ConfigureAwait(false)
                : await _client.Mcp.UpdateAsync(editor.ExistingId!, name).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                Upsert(info);
                CloseEditor();
                UpdateInstalled();
                RaiseChanged();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => editor.Fail(e));
        }
    }

    public async Task RemoveAsync(McpServerItemViewModel item)
    {
        item.IsBusy = true;
        try
        {
            await _client.Mcp.RemoveAsync(item.Id).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                Servers.Remove(item);
                UpdateInstalled();
                RaiseChanged();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
        }
        finally
        {
            _dispatcher.Post(() => item.IsBusy = false);
        }
    }
}
