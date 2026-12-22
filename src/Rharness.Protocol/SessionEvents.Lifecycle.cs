using System.Text.Json.Serialization;

namespace Rharness.Protocol;

/// <summary>Конец хода (одно <c>sendMessage</c> → один ход).</summary>
[JsonDerivedType(typeof(TurnEndEvent), Kinds.TurnEnd)]
public sealed record TurnEndEvent(string SessionId, long Seq, DateTime At, int DurationMs, StopReason StopReason) : SessionEvent(SessionId, Seq, At)
{
    /// <inheritdoc />
    public override string Kind => Kinds.TurnEnd;
}

/// <summary>Состояние процесса харнеса (карточка «Процесс»): жив / умер, код, хвост stderr (последние 4 КБ).</summary>
/// <param name="Pid">PID живого процесса.</param>
/// <param name="ExitCode">Код возврата умершего.</param>
/// <param name="Reason">Пояснение (например <c>crash</c>).</param>
/// <param name="StderrTail">Последние 4 КБ stderr.</param>
[JsonDerivedType(typeof(ProcessStateEvent), Kinds.ProcessState)]
public sealed record ProcessStateEvent(
    string SessionId,
    long Seq,
    DateTime At,
    ProcessState State,
    int? Pid = null,
    int? ExitCode = null,
    string? Reason = null,
    string? StderrTail = null) : SessionEvent(SessionId, Seq, At)
{
    /// <inheritdoc />
    public override string Kind => Kinds.ProcessState;
}

/// <summary>Последнее событие сессии; после него событий нет.</summary>
[JsonDerivedType(typeof(SessionEndEvent), Kinds.SessionEnd)]
public sealed record SessionEndEvent(string SessionId, long Seq, DateTime At, SessionEndReason Reason) : SessionEvent(SessionId, Seq, At)
{
    /// <inheritdoc />
    public override string Kind => Kinds.SessionEnd;
}
