using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Shell;

/// <summary>
/// Архив (features 2.12, 4.40): <c>session/archive</c> прячет закрытую строку из групп (она остаётся в <see cref="Archive"/>,
/// история читается) и возвращает её обратно. Строки, которых супервизор уже не знает, двигаем локально.
/// </summary>
public sealed partial class ShellViewModel
{
    public async Task ArchiveAsync(SessionListItemViewModel item)
    {
        try
        {
            await _client.Sessions.ArchiveAsync(item.SessionId, true).ConfigureAwait(false);
        }
        catch (RpcException e) when (e.Is(RpcErrorCode.SessionNotFound))
        {
            // строка истории, которой супервизор не знает — прячем у себя
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Error = ErrorText.Describe(e));
            return;
        }

        _dispatcher.Post(() =>
        {
            Detach(item);
            item.IsArchived = true;
            AddToArchive(item);
            item.IsHidden = !item.Matches(_searchText.Trim());
            Touch();
        });
    }

    public async Task UnarchiveAsync(SessionListItemViewModel item)
    {
        try
        {
            await _client.Sessions.ArchiveAsync(item.SessionId, false).ConfigureAwait(false);
        }
        catch (RpcException e) when (e.Is(RpcErrorCode.SessionNotFound))
        {
            // локально
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Error = ErrorText.Describe(e));
            return;
        }

        _dispatcher.Post(() =>
        {
            Archive.Remove(item);
            item.IsArchived = false;
            Attach(item);
            Touch();
        });
    }

    /// <summary>Строка на месте: архивная — в <see cref="Archive"/>, остальные — в группе (проект по id, «прочая папка» — по пути).</summary>
    private void Attach(SessionListItemViewModel item)
    {
        _items[item.SessionId] = item;
        item.Shell = this;
        if (item.IsArchived)
        {
            AddToArchive(item);
            return;
        }

        AddItem(item);
    }

    /// <summary>Строка в архив: архив — плоский список без дерева, отступ дочерней (Depth из группы проекта) здесь не показываем.</summary>
    private void AddToArchive(SessionListItemViewModel item)
    {
        item.Depth = 0;
        item.HasChildren = false;
        if (!Archive.Contains(item))
        {
            Archive.Add(item);
        }
    }

    /// <summary>Снять строку с места (группа или архив), не трогая реестр.</summary>
    private void Detach(SessionListItemViewModel item)
    {
        Archive.Remove(item);
        var group = GroupOf(item);
        if (group is not null && group.Remove(item.SessionId) && group.Sessions.Count == 0)
        {
            RemoveGroup(group);
        }
    }

    private ProjectGroupViewModel? GroupOf(SessionListItemViewModel item) =>
        _groups.GetValueOrDefault(ProjectGroupViewModel.Key(item.ProjectId, item.ProjectPath));

    private void RemoveGroup(ProjectGroupViewModel group)
    {
        _groups.Remove(ProjectGroupViewModel.Key(group.ProjectId, group.ProjectPath));
        Projects.Remove(group);
    }
}
