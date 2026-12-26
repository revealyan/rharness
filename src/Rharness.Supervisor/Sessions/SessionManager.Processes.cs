using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Processes;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Процессы и порты сессий (features 3.8, R0.6): <c>process/list</c> и <c>ports/list</c> — разовый замок дерева потомков
/// харнеса (пользователь открыл панель), <c>process/watch</c> — снимки уведомлениями <c>process/snapshot</c> каждые
/// <c>intervalMs</c> (минимум 1000, по умолчанию 2000), <c>process/unwatch</c> — тишина. Замок делает <see cref="ProcessSampler"/>
/// (настоящий ToolHelp/IpHelper на Windows, подмена в тестах); без сэмплера (не Windows) → NOT_SUPPORTED.
/// Работа синхронная, ошибка уходит в задачу — как у остальных методов; цикл подписки — SessionManager.Watch.cs.
/// </summary>
public sealed partial class SessionManager
{
    public const int MinWatchIntervalMs = 1000;

    public const int DefaultWatchIntervalMs = 2000;

    /// <summary>Потолок интервала: реже раз в минуту панель не обновляют.</summary>
    public const int MaxWatchIntervalMs = 60000;

    private readonly object _watchGate = new();

    private readonly Dictionary<string, ProcessWatch> _watches = new(StringComparer.Ordinal);

    /// <summary>Чем снимаются деревья и порты; на Windows — ToolHelp + IpHelper, в тестах подменяется фейками; null — не Windows.</summary>
    public ProcessSampler? Sampler { get; init; } = OperatingSystem.IsWindows() ? ProcessSampler.CreateSystem() : null;

    public Task<ProcessListResult> ProcessesAsync(SessionFilterParams parms, CancellationToken ct) => Guard(() =>
    {
        var sampler = RequireSampler(Methods.ProcessList);
        var at = DateTime.UtcNow;
        return Task.FromResult(new ProcessListResult(Live(parms.SessionId).SelectMany(s => Sample(sampler, s, at).Processes).ToArray()));
    });

    public Task<PortsListResult> PortsAsync(SessionFilterParams parms, CancellationToken ct) => Guard(() =>
    {
        var sampler = RequireSampler(Methods.PortsList);
        var at = DateTime.UtcNow;
        return Task.FromResult(new PortsListResult(Live(parms.SessionId).SelectMany(s => Sample(sampler, s, at).Ports).ToArray()));
    });

    public Task<EmptyResult> WatchAsync(ProcessWatchParams parms, CancellationToken ct) => Guard(() =>
    {
        RequireSampler(Methods.ProcessWatch);
        StartWatch(Find(parms.SessionId), WatchInterval(parms.IntervalMs));
        return Task.FromResult(new EmptyResult());
    });

    /// <summary>Идемпотентно: подписки не было (сессия уже умерла, незнакомый id) — тоже <c>{}</c>.</summary>
    public Task<EmptyResult> UnwatchAsync(ProcessUnwatchParams parms, CancellationToken ct) => Guard(() =>
    {
        SessionErrors.Require(parms.SessionId, "sessionId");
        StopWatch(parms.SessionId);
        return Task.FromResult(new EmptyResult());
    });

    /// <summary>Интервал в пределах минимума и максимума; null — по умолчанию.</summary>
    public static int WatchInterval(int? requested) =>
        Math.Clamp(requested ?? DefaultWatchIntervalMs, MinWatchIntervalMs, MaxWatchIntervalMs);

    /// <summary>Есть ли подписка на сессию (тесты и диагностика).</summary>
    public bool IsWatched(string sessionId)
    {
        lock (_watchGate)
        {
            return _watches.ContainsKey(sessionId);
        }
    }

    private ProcessSampler RequireSampler(string feature) => Sampler ?? throw SessionErrors.NotSupported(feature);

    /// <summary>Живые опубликованные сессии: одну по id (незнакомая → SESSION_NOT_FOUND) или все, у кого известен pid.</summary>
    private List<ManagedSession> Live(string? sessionId)
    {
        if (sessionId is not null)
        {
            return [Find(sessionId)];
        }

        lock (_gate)
        {
            return _sessions.Values.Where(s => s.IsPublished && s.Pid is not null).ToList();
        }
    }

    /// <summary>Замок сессии; pid неизвестен (процесс умер, событие ещё не докатилось) — PROCESS_DIED.</summary>
    private static (ProcessInfo[] Processes, PortInfo[] Ports) Sample(ProcessSampler sampler, ManagedSession session, DateTime at) =>
        session.Pid is { } pid
            ? sampler.Sample(session.SessionId, pid, at)
            : throw SessionErrors.ProcessDied(session.SessionId, null, null);
}
