using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Сессии в памяти (блок Sessions, docs/blocks.md): старт (SessionManager.Start.cs), сообщение / прервать /
/// закрыть / respond (SessionManager.Operations.cs), список; лимит параллельных. Сессия = адаптер + насос событий
/// + ожидающие апрувы (<see cref="Broker"/>). Закрытие супервизора (EOF на stdin) убивает все сессии —
/// <see cref="DisposeAsync"/> из composition root.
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
    SessionManagerOptions? options = null,
    KeyAccounts? keyAccounts = null) : IAsyncDisposable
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

    /// <summary>Опубликованная сессия по id; иначе — <c>SESSION_NOT_FOUND</c> (или -32602, если id пуст).</summary>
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
