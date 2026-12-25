using Rharness.Protocol;

namespace Rharness.Adapters;

/// <summary>
/// Нумерует события сессии: <c>seq</c> по возрастанию без пропусков с 1, <c>at</c> — момент события (UTC).
/// Выдача номера и запись в приёмник — под одним замком: события из разных потоков (чтение stdout, ответ
/// на апрув) попадают в канал в порядке номеров. Пропуск <c>seq</c> для оболочки = потеря транспортом.
/// </summary>
public sealed class EventSequence(string sessionId, Action<SessionEvent> sink)
{
    private readonly object _lock = new();
    private long _seq;

    public string SessionId { get; } = sessionId;

    /// <summary>Следующее событие: создаётся фабрикой с уже проставленными <c>seq</c> и <c>at</c> и сразу уходит в приёмник.</summary>
    public T Next<T>(Func<long, DateTime, T> create)
        where T : SessionEvent
    {
        lock (_lock)
        {
            var evt = create(++_seq, DateTime.UtcNow);
            sink(evt);
            return evt;
        }
    }
}
