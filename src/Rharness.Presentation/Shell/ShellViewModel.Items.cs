namespace Rharness.Presentation.Shell;

/// <summary>Строки сайдбара: реестр по id, группы по проекту (создаются/уходят вместе с первой/последней строкой), пересортировка и счётчики.</summary>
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
        if (!_groups.TryGetValue(item.ProjectPath, out var group))
        {
            group = new ProjectGroupViewModel(item.ProjectPath);
            _groups[item.ProjectPath] = group;
            Projects.Add(group);
        }

        group.Add(item);
    }

    private void Remove(string sessionId)
    {
        if (!_items.Remove(sessionId, out var item))
        {
            return;
        }

        if (_groups.TryGetValue(item.ProjectPath, out var group) && group.Remove(sessionId) && group.Sessions.Count == 0)
        {
            _groups.Remove(item.ProjectPath);
            Projects.Remove(group);
        }
    }

    /// <summary>Что-то поменялось: проекты по свежести (последние сверху), счётчики.</summary>
    private void Touch()
    {
        var ordered = Projects.OrderByDescending(group => group.LastEventAt).ToList();
        for (var index = 0; index < ordered.Count; index++)
        {
            var current = Projects.IndexOf(ordered[index]);
            if (current != index)
            {
                Projects.Move(current, index);
            }
        }

        RaiseChanged(nameof(TotalCount), nameof(WaitingCount), nameof(CountersText));
    }
}
