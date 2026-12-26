using Rharness.Protocol;
using Rharness.Supervisor.Processes;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Цикл подписки <c>process/watch</c> (features 3.8): снимает дерево и порты сессии каждые <see cref="ProcessWatch.IntervalMs"/>
/// и шлёт <c>process/snapshot</c>. Один цикл на сессию — повторный watch меняет интервал. Останавливается сам, когда харнес
/// умер (pid исчез) или канал сломан; извне — <see cref="StopWatch"/> (unwatch, закрытие сессии). Такт, на котором ОС отказала
/// (ToolHelp/IpHelper бросили), пропускается — панель просто не обновится раз; ошибка записи в канал гасит подписку.
/// </summary>
public sealed partial class SessionManager
{
    private void StartWatch(ManagedSession session, int intervalMs)
    {
        ProcessWatch watch;
        lock (_watchGate)
        {
            if (_watches.Remove(session.SessionId, out var previous))
            {
                previous.Stop();
            }

            watch = _watches[session.SessionId] = new ProcessWatch(intervalMs);
        }

        _ = Task.Run(() => WatchAsync(session, watch));
    }

    private void StopWatch(string sessionId)
    {
        ProcessWatch? watch;
        lock (_watchGate)
        {
            _watches.Remove(sessionId, out watch);
        }

        watch?.Stop();
    }

    private async Task WatchAsync(ManagedSession session, ProcessWatch watch)
    {
        var ct = watch.Token;
        try
        {
            await session.ProcessStateSeen.WaitAsync(ProcessStateWait, ct); // насос мог ещё не применить processState running
            while (!ct.IsCancellationRequested)
            {
                if (session.Pid is not { } pid)
                {
                    StopWatch(session.SessionId); // харнес умер — оболочка узнает из processState/sessionEnd
                    return;
                }

                if (TrySample(session, pid) is { } snapshot)
                {
                    await outbound.NotifyProcessSnapshotAsync(snapshot, ct);
                }

                await Task.Delay(watch.IntervalMs, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // остановлен
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // канал сломан (оболочка ушла) — подписка гаснет, без шума
            StopWatch(session.SessionId);
        }
    }

    /// <summary>Последняя ошибка снимка в цикле подписки (такт пропущен) — для диагностики и тестов; null — сбоев не было.</summary>
    public string? LastWatchFailure { get; private set; }

    /// <summary>Снимок такта; null — ОС отказала (ToolHelp/IpHelper бросили), такт пропущен.</summary>
    private ProcessSnapshotNotification? TrySample(ManagedSession session, int pid)
    {
        try
        {
            var at = DateTime.UtcNow;
            var (processes, ports) = Sampler!.Sample(session.SessionId, pid, at);
            return new ProcessSnapshotNotification(session.SessionId, at, processes, ports);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LastWatchFailure = e.GetType().Name + ": " + e.Message;
            return null;
        }
    }
}
