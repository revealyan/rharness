namespace Rharness.Presentation.Shell;

/// <summary>Строки сайдбара: реестр по id, группы (проект по id / «прочая папка» по пути; создаются и уходят вместе с первой/последней строкой), пересортировка и счётчики.</summary>
public sealed partial class ShellViewModel
{
    /// <summary>Строка по id (создаётся с тем, что известно; остальное доделает <c>session/list</c>).</summary>
    internal SessionListItemViewModel ItemFor(string sessionId, string harness = "", string accountId = "", string projectPath = "")
    {
        if (_items.TryGetValue(sessionId, out var item))
        {
            return item;
        }

        item = new SessionListItemViewModel(sessionId, harness, accountId, projectPath);
        AddItem(item);
        return item;
    }

    private void AddItem(SessionListItemViewModel item)
    {
        _items[item.SessionId] = item;
        item.Shell = this;
        var group = GroupFor(item);
        group.Shell = this;
        group.Add(item);
    }

    private void Remove(string sessionId)
    {
        if (!_items.Remove(sessionId, out var item))
        {
            return;
        }

        Archive.Remove(item);
        var group = GroupOf(item);
        if (group is not null && group.Remove(sessionId) && group.Sessions.Count == 0)
        {
            RemoveGroup(group);
        }
    }

    /// <summary>Что-то поменялось: группы по свежести (последние сверху, пустые проекты — ниже, по имени), счётчики.</summary>
    private void Touch()
    {
        var ordered = Projects.OrderByDescending(group => group.LastEventAt ?? DateTime.MinValue)
            .ThenBy(group => group.LastEventAt is null ? group.Name : string.Empty)
            .ToList();
        for (var index = 0; index < ordered.Count; index++)
        {
            var current = Projects.IndexOf(ordered[index]);
            if (current != index)
            {
                Projects.Move(current, index);
            }
        }

        RaiseChanged(nameof(TotalCount), nameof(WaitingCount), nameof(CountersText));
        RaiseSidebarCounters();
    }
}
