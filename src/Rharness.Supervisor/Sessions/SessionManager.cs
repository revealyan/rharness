using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Сессии в памяти (блок Sessions, docs/blocks.md): старт (см. SessionManager.Start.cs), сообщение, прервать,
/// закрыть, список; лимит параллельных. Сессия = адаптер + насос событий + ожидающие апрувы (<see cref="Broker"/>).
/// Закрытие супервизора (EOF на stdin) убивает все сессии — <see cref="DisposeAsync"/> из composition root.
/// </summary>
/// <param name="locateLaunch">Как запустить харнес каталога; null — не установлен (HARNESS_NOT_INSTALLED).</param>
/// <param name="adapterFactory">Новый адаптер на сессию (ClaudeAdapter с SystemProcessLauncher; в тестах — фейк).</param>
public sealed partial class SessionManager(
    HarnessCatalog catalog,
    Func<HarnessDefinition, HarnessLaunch?> locateLaunch,
    IAccountProvider accounts,
    IFileSystem fileSystem,
    RunSpecBuilder specBuilder,
    Func<IHarnessAdapter> adapterFactory,
    OutboundCalls outbound,
    SessionManagerOptions? options = null) : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<string, ManagedSession> _sessions = new(StringComparer.Ordinal);

    /// <summary>Сессии в момент запуска процесса (ещё не в списке) — входят в лимит.</summary>
    private int _starting;

    public SessionManagerOptions Options { get; } = options ?? SessionManagerOptions.Default;

    public ApprovalBroker Broker { get; } = new(outbound, options?.ApprovalTimeoutMs ?? ApprovalBroker.DefaultTimeoutMs);

    /// <summary>Опубликованные сессии по времени старта: starting в список не попадает, exited — остаётся, пока не закрыта.</summary>
    public IReadOnlyList<SessionSnapshot> List()
    {
        var now = DateTime.UtcNow;
        lock (_gate)
        {
            return _sessions.Values
                .Where(s => s.IsPublished)
                .Select(s => s.Snapshot(now, Options.SilentAfter))
                .OrderBy(s => s.CreatedAt)
                .ToArray();
        }
    }

    /// <summary>Одно сообщение — один ход; ход уже идёт → <c>SESSION_BUSY</c> (очередь промптов — не в сборке 1).</summary>
    public async Task<EmptyResult> SendMessageAsync(SessionSendMessageParams parms, CancellationToken ct)
    {
        var session = Find(parms.SessionId);
        SessionErrors.Require(parms.Text, "text");
        switch (session.EnterTurn())
        {
            case SessionAccess.Died:
                throw Died(session);
            case SessionAccess.Busy:
                throw SessionErrors.SessionBusy(session.SessionId);
        }

        try
        {
            await session.Adapter.SendMessageAsync(parms.Text, ct);
        }
        catch
        {
            session.TurnAborted();
            throw;
        }

        return new EmptyResult();
    }

    /// <summary>Прервать ход; эффекта нет, если ход не идёт. Без cap <c>interrupt</c> → <c>NOT_SUPPORTED</c>.</summary>
    public async Task<EmptyResult> InterruptAsync(SessionInterruptParams parms, CancellationToken ct)
    {
        var session = Find(parms.SessionId);
        if (!session.Adapter.Capabilities.Interrupt)
        {
            throw SessionErrors.NotSupported("interrupt");
        }

        if (session.IsExited)
        {
            throw Died(session);
        }

        if (session.CanInterrupt())
        {
            await session.Adapter.InterruptAsync(ct);
        }

        return new EmptyResult();
    }

    /// <summary>Kill-tree; события <c>processState</c> и <c>sessionEnd</c> уходят в канал до ответа, после которого сессии в списке нет.</summary>
    public async Task<EmptyResult> CloseAsync(SessionCloseParams parms, CancellationToken ct)
    {
        ManagedSession session;
        lock (_gate)
        {
            session = Find(parms.SessionId);
            _sessions.Remove(session.SessionId);
        }

        await TearDownAsync(session);
        return new EmptyResult();
    }

    /// <summary><c>approval/respond</c>: решение передаётся ожидающему запросу; ошибка — если апрув уже закрыт.
    /// Работа синхронная, но ошибка уходит в задачу, а не бросается на вызове — как у остальных методов.</summary>
    public Task<EmptyResult> ResolveApprovalAsync(ApprovalRespondParams parms, CancellationToken ct)
    {
        try
        {
            SessionErrors.Require(parms.ApprovalId, "approvalId");
            Broker.Resolve(parms.ApprovalId, parms.Decision);
            return Task.FromResult(new EmptyResult());
        }
        catch (RpcException e)
        {
            return Task.FromException<EmptyResult>(e);
        }
    }

    /// <summary>Конец работы супервизора: убить все сессии (Job Object заменяет kill-tree адаптера).</summary>
    public async ValueTask DisposeAsync()
    {
        ManagedSession[] sessions;
        lock (_gate)
        {
            sessions = _sessions.Values.ToArray();
            _sessions.Clear();
        }

        foreach (var session in sessions)
        {
            await TearDownAsync(session);
        }
    }

    /// <summary>Закрыть сессию: снять апрувы, убить дерево, дождаться насоса — последние события уже в канале.</summary>
    private async Task TearDownAsync(ManagedSession session)
    {
        try
        {
            await session.DisposeAsync();
            if (session.Pump is { } pump)
            {
                await pump;
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // процесс не убился или канал сломан — сессию всё равно забываем
        }

        Broker.Forget(session);
    }

    private ManagedSession Find(string? id)
    {
        var sessionId = SessionErrors.Require(id, "sessionId");
        lock (_gate)
        {
            if (!_sessions.TryGetValue(sessionId, out var session) || !session.IsPublished)
            {
                throw SessionErrors.SessionNotFound(sessionId);
            }

            return session;
        }
    }

    private static RpcException Died(ManagedSession session)
    {
        var (exitCode, stderrTail) = session.DeathDetails();
        return SessionErrors.ProcessDied(session.SessionId, exitCode, stderrTail);
    }
}
