using Rharness.Client;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Shell;

/// <summary>Сайдбар и сессии: <c>session/list</c> → группы, новая сессия (черновик), открытие строки, закрытие, пересортировка.</summary>
public sealed partial class ShellViewModel
{
    private readonly SupervisorClient _client;
    private readonly IUiDispatcher _dispatcher;

    /// <summary><c>session/list</c> → сайдбар: новые строки, обновление известных, уход исчезнувших.</summary>
    public async Task RefreshAsync()
    {
        _dispatcher.Post(() =>
        {
            IsLoading = true;
            Error = null;
        });
        try
        {
            var list = await _client.Sessions.ListAsync().ConfigureAwait(false);
            _dispatcher.Post(() => Apply(list));
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Error = ErrorText.Describe(e));
        }
        finally
        {
            _dispatcher.Post(() => IsLoading = false);
        }
    }

    private void Apply(SessionListResult list)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var info in list.Sessions)
        {
            seen.Add(info.SessionId);
            if (_items.TryGetValue(info.SessionId, out var existing))
            {
                existing.Apply(info);
            }
            else
            {
                AddItem(SessionListItemViewModel.From(info));
            }
        }

        foreach (var gone in _items.Values.Where(item => !seen.Contains(item.SessionId)).ToList())
        {
            Remove(gone.SessionId);
        }

        Touch();
    }

    /// <summary>Новая сессия — черновик: чипы подставлены (харнес из установленных, аккаунт из рабочих, проект — последний).</summary>
    public SessionViewModel NewSession()
    {
        var session = new SessionViewModel(_client, _dispatcher);
        var harness = _installedHarnesses.FirstOrDefault() ?? "claude";
        session.Composer.Harness.SetOptions(_installedHarnesses.Select(name => new ChipOption<string>(name, name)).ToArray(), harness);
        var account = _accounts.FirstOrDefault(candidate => candidate.Status == AccountStatus.Valid) ?? _accounts.FirstOrDefault();
        session.Composer.Account.SetOptions(_accounts.Select(candidate => new ChipOption<string>(candidate.Id, candidate.Name)).ToArray(), account?.Id);
        session.Composer.Project.Value = _items.Values.OrderByDescending(item => item.LastEventAt ?? item.CreatedAt).Select(item => item.ProjectPath).FirstOrDefault() ?? string.Empty;
        Wire(session);
        Sessions.Add(session);
        ActiveSession = session;
        return session;
    }

    /// <summary>Открыть строку: view-model с транскриптом один на сессию; для listed-сессии создаётся «прикреплённый» к id.</summary>
    public SessionViewModel Open(SessionListItemViewModel item)
    {
        if (!_opened.TryGetValue(item.SessionId, out var session))
        {
            session = new SessionViewModel(_client, _dispatcher);
            session.Attach(item.SessionId, item.Harness, item.AccountId, item.ProjectPath, item.Model);
            session.Title = item.Title;
            Wire(session);
            _opened[item.SessionId] = session;
            Sessions.Add(session);
        }

        ActiveSession = session;
        return session;
    }

    /// <summary>Закрыть сессию из сайдбара: <c>session/close</c>; строка уйдёт событием <c>sessionEnd closed</c>.</summary>
    public async Task CloseAsync(SessionListItemViewModel item)
    {
        try
        {
            await _client.Sessions.CloseAsync(item.SessionId).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Error = ErrorText.Describe(e));
        }
    }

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

    /// <summary>Что-то поменялось: проекты по свежести, счётчики.</summary>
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
