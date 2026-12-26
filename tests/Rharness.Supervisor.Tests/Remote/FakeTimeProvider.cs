namespace Rharness.Supervisor.Tests.Remote;

/// <summary>
/// Время для теста TTL (R0.10a): <see cref="Advance"/> двигает «сейчас» и запускает таймеры, чей срок наступил, —
/// так Task.Delay(delay, TimeProvider, ct) в RemoteControl завершается без реального ожидания.
/// </summary>
internal sealed class FakeTimeProvider : TimeProvider
{
    private readonly List<FakeTimer> _timers = [];
    private DateTimeOffset _now = DateTimeOffset.Parse("2026-12-26T12:00:00Z");

    public DateTimeOffset Now => _now;

    public override DateTimeOffset GetUtcNow() => _now;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new FakeTimer(callback, state, () => _now);
        timer.Change(dueTime, period);
        lock (_timers)
        {
            _timers.Add(timer);
        }

        return timer;
    }

    /// <summary>Продвинуть часы; таймеры с наступившим сроком (и не отменённые) срабатывают.</summary>
    public void Advance(TimeSpan by)
    {
        _now = _now.Add(by);
        FakeTimer[] due;
        lock (_timers)
        {
            _timers.RemoveAll(t => t.Disposed);
            due = [.. _timers.Where(t => t.Due <= _now)];
        }

        foreach (var timer in due)
        {
            timer.Fire();
        }
    }

    /// <summary>Живые таймеры — проверить, что после disable ничего не висит.</summary>
    public int LiveTimers
    {
        get
        {
            lock (_timers)
            {
                return _timers.Count(t => !t.Disposed);
            }
        }
    }

    private sealed class FakeTimer(TimerCallback callback, object? state, Func<DateTimeOffset> now) : ITimer
    {
        public DateTimeOffset Due { get; private set; } = DateTimeOffset.MaxValue;

        public bool Disposed { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            Due = dueTime == Timeout.InfiniteTimeSpan ? DateTimeOffset.MaxValue : now().Add(dueTime);
            return true;
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }

        public void Dispose() => Disposed = true;

        public void Fire() => Task.Run(() => callback(state));
    }
}
