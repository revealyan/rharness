using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Storage;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Сессии в памяти (блок Sessions, docs/blocks.md): старт (SessionManager.Start.cs), сообщение / прервать /
/// закрыть / respond (SessionManager.Operations.cs), список, история и имя (SessionManager.History.cs), продолжение
/// (SessionManager.Resume.cs); лимит параллельных. Сессия = адаптер + насос событий + ожидающие апрувы
/// (<see cref="Broker"/>). Закрытие супервизора (EOF на stdin) убивает все сессии — <see cref="DisposeAsync"/>
/// из composition root; строки хранилища остаются и переживают перезапуск (R0.5).
/// </summary>
/// <param name="locateLaunch">Как запустить харнес каталога; null — не установлен (HARNESS_NOT_INSTALLED).</param>
/// <param name="adapterFactory">Новый адаптер на сессию по харнесу каталога (ClaudeAdapter с SystemProcessLauncher, CodexAdapter — R0.11a; в тестах — фейк).</param>
/// <param name="store">Хранилище транскриптов (АДР-006); <see cref="NullSessionStore.None"/> — без истории.</param>
/// <param name="options">Лимиты и таймауты; null — <see cref="SessionManagerOptions.Default"/>.</param>
/// <param name="projects">Проекты сайдбара (R0.3) — та же база, что <paramref name="store"/>, отдельным интерфейсом; null — без проектов.</param>
/// <param name="titler">Фоновые микрозапросы модели — имя сессии и саммари переноса (R0.5c); null — имя остаётся из промпта, перенос — с фрагментом переписки.</param>
public sealed partial class SessionManager(
    HarnessCatalog catalog,
    Func<HarnessDefinition, HarnessLaunch?> locateLaunch,
    IAccountProvider accounts,
    IFileSystem fileSystem,
    RunSpecBuilder specBuilder,
    Func<HarnessDefinition, IHarnessAdapter> adapterFactory,
    OutboundCalls outbound,
    ISessionStore store,
    SessionManagerOptions? options = null,
    KeyAccounts? keyAccounts = null,
    IProjectStore? projects = null,
    ISessionTitler? titler = null) : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<string, ManagedSession> _sessions = new(StringComparer.Ordinal);

    /// <summary>Сессии в момент запуска процесса (ещё не в списке) — входят в лимит.</summary>
    private int _starting;

    public SessionManagerOptions Options { get; } = options ?? SessionManagerOptions.Default;

    /// <summary>Проекты сайдбара: привязка сессии при старте, методы <c>project/*</c> (R0.3).</summary>
    public IProjectStore Projects { get; } = projects ?? NullProjectStore.None;

    /// <summary>Файловая система блока — <c>project/create</c> проверяет, что папка есть.</summary>
    public IFileSystem FileSystem => fileSystem;

    public ApprovalBroker Broker { get; } = new(outbound, options?.ApprovalTimeoutMs ?? ApprovalBroker.DefaultTimeoutMs);

    /// <summary>
    /// Живые сессии по времени старта (starting в список не попадает, exited — остаётся, пока не закрыта), затем
    /// закрытые и умершие из хранилища, которых нет в памяти (пережили перезапуск супервизора), — последние сверху.
    /// Архивные строки хранилища — только с <paramref name="includeArchived"/> (живые в архив не попадают).
    /// </summary>
    public IReadOnlyList<SessionSnapshot> List(bool includeArchived = false)
    {
        var now = DateTime.UtcNow;
        List<SessionSnapshot> live;
        HashSet<string> known;
        lock (_gate)
        {
            live = [.. _sessions.Values.Where(s => s.IsPublished).Select(s => s.Snapshot(now, Options.SilentAfter)).OrderBy(s => s.CreatedAt)];
            known = [.. _sessions.Keys];
        }

        // базу читаем вне замка сессий: диск может быть медленным, а список зовут часто
        return [.. live, .. store.List(includeArchived).Where(r => !known.Contains(r.Id)).Select(SessionSnapshot.FromRecord)];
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

    /// <summary>Живая сессия, если она есть (без ошибки) — для методов, которым подходит и строка хранилища.</summary>
    private ManagedSession? FindLive(string id)
    {
        lock (_gate)
        {
            return _sessions.TryGetValue(id, out var session) && session.IsPublished ? session : null;
        }
    }

    /// <summary>Сессия известна хотя бы хранилищу (закрытая после перезапуска) — иначе <c>SESSION_NOT_FOUND</c>.</summary>
    private ManagedSession? FindKnown(string? id)
    {
        var sessionId = SessionErrors.Require(id, "sessionId");
        return FindLive(sessionId) ?? (store.Find(sessionId) is null ? throw SessionErrors.SessionNotFound(sessionId) : null);
    }

    private static RpcException Died(ManagedSession session)
    {
        var (exitCode, stderrTail) = session.DeathDetails();
        return SessionErrors.ProcessDied(session.SessionId, exitCode, stderrTail);
    }
}
