using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Processes;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Процессы и порты сессий (features 3.8, R0.6): <c>process/list</c> и <c>ports/list</c> — разовый замок дерева потомков
/// харнеса (пользователь открыл панель), <c>process/watch</c> — снимки уведомлениями <c>process/snapshot</c> каждые
/// <c>intervalMs</c> (минимум 1000, по умолчанию 2000), <c>process/unwatch</c> — тишина. Замок делает <see cref="ProcessSampler"/>
/// (настоящий ToolHelp/IpHelper на Windows, подмена в тестах); без сэмплера (не Windows) → NOT_SUPPORTED.
/// pid харнеса узнаём из <c>processState running</c> — событие насос применяет асинхронно, поэтому ждём его
/// (<see cref="ManagedSession.ProcessStateSeen"/>), а не спешим с PROCESS_DIED. Цикл подписки — SessionManager.Watch.cs.
/// </summary>
public sealed partial class SessionManager
{
    public const int MinWatchIntervalMs = 1000;

    public const int DefaultWatchIntervalMs = 2000;

    /// <summary>Потолок интервала: реже раз в минуту панель не обновляют.</summary>
    public const int MaxWatchIntervalMs = 60000;

    /// <summary>Сколько ждать первого <c>processState</c> опубликованной сессии: дольше — PROCESS_DIED (чего быть не должно).</summary>
    public static readonly TimeSpan ProcessStateWait = TimeSpan.FromSeconds(5);

    private readonly object _watchGate = new();

    private readonly Dictionary<string, ProcessWatch> _watches = new(StringComparer.Ordinal);

    /// <summary>Чем снимаются деревья и порты; на Windows — ToolHelp + IpHelper, в тестах подменяется фейками; null — не Windows.</summary>
    public ProcessSampler? Sampler { get; init; } = OperatingSystem.IsWindows() ? ProcessSampler.CreateSystem() : null;

    public async Task<ProcessListResult> ProcessesAsync(SessionFilterParams parms, CancellationToken ct)
    {
        var sampler = RequireSampler(Methods.ProcessList);
        return new ProcessListResult(await Rows(parms.SessionId, sampler, r => r.Processes, ct));
    }

    public async Task<PortsListResult> PortsAsync(SessionFilterParams parms, CancellationToken ct)
    {
        var sampler = RequireSampler(Methods.PortsList);
        return new PortsListResult(await Rows(parms.SessionId, sampler, r => r.Ports, ct));
    }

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

    /// <summary>
    /// Замок живых сессий: одна по id (незнакомая → SESSION_NOT_FOUND, умершая → PROCESS_DIED) или все опубликованные,
    /// у которых процесс ещё жив; каждая — дожидается первого <c>processState</c> (насос применяет его асинхронно).
    /// </summary>
    private async Task<T[]> Rows<T>(string? sessionId, ProcessSampler sampler, Func<(ProcessInfo[] Processes, PortInfo[] Ports), T[]> pick, CancellationToken ct)
    {
        List<ManagedSession> sessions;
        lock (_gate)
        {
            sessions = sessionId is not null ? [Find(sessionId)] : _sessions.Values.Where(s => s.IsPublished).ToList();
        }

        var samples = await Task.WhenAll(sessions.Select(s => SampleAsync(sampler, s, ct)));
        if (sessionId is not null && samples[0] is null)
        {
            throw SessionErrors.ProcessDied(sessionId, null, null);
        }

        List<T> rows = [];
        foreach (var sample in samples)
        {
            if (sample is { } snapshot)
            {
                rows.AddRange(pick(snapshot));
            }
        }

        return rows.ToArray();
    }

    /// <summary>Замок в пуле потоков (ToolHelp на сотни процессов — не в цикле чтения канала); умерший харнес — null.</summary>
    private static async Task<(ProcessInfo[] Processes, PortInfo[] Ports)?> SampleAsync(ProcessSampler sampler, ManagedSession session, CancellationToken ct)
    {
        try
        {
            await session.ProcessStateSeen.WaitAsync(ProcessStateWait, ct);
        }
        catch (TimeoutException)
        {
            return null; // processState не пришёл за 5 с — процесса нет
        }

        return session.Pid is { } pid
            ? await Task.Run(() => sampler.Sample(session.SessionId, pid, DateTime.UtcNow), ct)
            : null;
    }
}
