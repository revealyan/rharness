using Rharness.Client;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Shell;

/// <summary>Сайдбар и сессии: <c>session/list</c> → группы, новая сессия (черновик), открытие строки, закрытие. Строки и сортировка — в ShellViewModel.Items.</summary>
public sealed partial class ShellViewModel
{
    private readonly SupervisorClient _client;
    private readonly IUiDispatcher _dispatcher;

    /// <summary><c>session/list</c> (с архивом — архивная часть уходит в <see cref="Archive"/>, R0.3) и <c>project/list</c> →
    /// сайдбар: новые строки, обновление известных, уход исчезнувших, группы проектов.</summary>
    public async Task RefreshAsync()
    {
        _dispatcher.Post(() =>
        {
            IsLoading = true;
            Error = null;
        });
        try
        {
            var list = await _client.Sessions.ListAsync(includeArchived: true).ConfigureAwait(false);
            ProjectListResult? projects = null;
            try
            {
                projects = await _client.Projects.ListAsync().ConfigureAwait(false);
            }
            catch (RpcException e) when (e.Is(RpcErrorCode.MethodNotFound))
            {
                // старый супервизор без project/* — группы по папкам, как раньше
            }

            var listed = projects;
            _dispatcher.Post(() =>
            {
                Apply(list);
                if (listed is not null)
                {
                    ApplyProjects(listed);
                }
            });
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
            SessionListItemViewModel item;
            if (_items.TryGetValue(info.SessionId, out var existing))
            {
                // сменился проект или строка ушла в архив / вернулась — переводим на новое место
                if (existing.IsArchived != info.Archived || existing.ProjectId != info.ProjectId)
                {
                    Detach(existing);
                    existing.Apply(info);
                    Attach(existing);
                }
                else
                {
                    existing.Apply(info);
                }

                item = existing;
            }
            else
            {
                item = SessionListItemViewModel.From(info);
                Attach(item);
            }

            if (!item.IsArchived && item.ParentId is null)
            {
                item.IsHidden = !item.Matches(_searchText.Trim());
            }
        }

        foreach (var gone in _items.Values.Where(item => !seen.Contains(item.SessionId)).ToList())
        {
            Remove(gone.SessionId);
        }

        ApplyFilter();
        Touch();
    }

    /// <summary>
    /// Новая сессия — черновик: чипы подставлены (харнес из установленных, аккаунт и модель — база харнеса, иначе рабочий
    /// аккаунт и модель харнеса по умолчанию; проект — последний). База — features 4.6 (R0.8a): супервизор взял бы её и без
    /// чипов, но человек должен видеть, с чем стартует.
    /// </summary>
    public SessionViewModel NewSession()
    {
        var session = new SessionViewModel(_client, _dispatcher);
        var harness = _installedHarnesses.FirstOrDefault() ?? "claude";
        session.Composer.Harness.SetOptions(_installedHarnesses.Select(name => new ChipOption<string>(name, name)).ToArray(), harness);
        var defaults = _defaults.GetValueOrDefault(harness);
        var preferred = defaults?.AccountId is { } defaultId && _accounts.Any(account => account.Id == defaultId)
            ? defaultId
            : (_accounts.FirstOrDefault(candidate => candidate.Status == AccountStatus.Valid) ?? _accounts.FirstOrDefault())?.Id;
        session.Composer.Account.SetOptions(_accounts.Select(candidate => new ChipOption<string>(candidate.Id, candidate.Name)).ToArray(), preferred);
        session.Composer.Model.Value = defaults?.Model ?? string.Empty;
        session.Composer.Project.Value = _items.Values.OrderByDescending(item => item.LastEventAt ?? item.CreatedAt).Select(item => item.ProjectPath).FirstOrDefault() ?? string.Empty;
        Wire(session);
        Sessions.Add(session);
        ActiveSession = session;
        return session;
    }

    /// <summary>Открыть строку: view-model с транскриптом один на сессию; для listed-сессии создаётся «прикреплённый» к id
    /// и грузит историю из <c>session/history</c> (живая — тоже: при переподключении транскрипт обязан быть на месте, 7.5).</summary>
    public SessionViewModel Open(SessionListItemViewModel item)
    {
        if (!_opened.TryGetValue(item.SessionId, out var session))
        {
            session = new SessionViewModel(_client, _dispatcher);
            session.Attach(item.SessionId, item.Harness, item.AccountId, item.ProjectPath, item.Model, item.CreatedAt, item.Title, item.ParentId, item.EndReason, item.State);
            Wire(session);
            _opened[item.SessionId] = session;
            Sessions.Add(session);
            _ = session.LoadHistoryAsync();
        }

        ActiveSession = session;
        return session;
    }

    /// <summary>Закрыть сессию из сайдбара: <c>session/close</c>; событие <c>sessionEnd closed</c> закроет вид, строка останется
    /// «закрыта». Прошлой сессии, которой супервизор уже не знает (перезапуск), — ничего не делать, это не ошибка.</summary>
    public async Task CloseAsync(SessionListItemViewModel item)
    {
        try
        {
            await _client.Sessions.CloseAsync(item.SessionId).ConfigureAwait(false);
        }
        catch (RpcException e) when (e.Is(RpcErrorCode.SessionNotFound))
        {
            // строка истории — процесс давно умер
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Error = ErrorText.Describe(e));
        }
    }
}
