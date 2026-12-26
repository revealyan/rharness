using System.Text.Json.Serialization;

namespace Rharness.Protocol;

/// <summary>Конец хода (одно <c>sendMessage</c> → один ход).</summary>
public sealed record TurnEndEvent(string SessionId, long Seq, DateTime At, int DurationMs, StopReason StopReason) : SessionEvent(SessionId, Seq, At)
{
    /// <inheritdoc />
    [JsonIgnore]
    public override string Kind => Kinds.TurnEnd;
}

/// <summary>Чем вызвана компрессия контекста: человек (<c>/compact</c>) или автокомпакт харнеса.</summary>
public enum CompactTrigger { Manual, Auto }

/// <summary>
/// Контекст сжат (Claude Code: <c>system/compact_boundary</c>): раньше история до этой точки заменена саммари.
/// Ставится по <c>session/command compact</c> и при автокомпакте; оболочка рисует разделитель в транскрипте,
/// счётчик контекста (features 3.2) — пересчитывается из следующего <c>usage</c>.
/// </summary>
/// <param name="Trigger">Кто вызвал.</param>
/// <param name="PreTokens">Токенов до сжатия.</param>
/// <param name="PostTokens">Токенов после (саммари).</param>
/// <param name="DurationMs">Сколько длилось.</param>
public sealed record CompactBoundaryEvent(
    string SessionId,
    long Seq,
    DateTime At,
    CompactTrigger Trigger,
    int? PreTokens = null,
    int? PostTokens = null,
    int? DurationMs = null) : SessionEvent(SessionId, Seq, At)
{
    /// <inheritdoc />
    [JsonIgnore]
    public override string Kind => Kinds.CompactBoundary;
}

/// <summary>Состояние процесса харнеса (карточка «Процесс»): жив / умер, код, хвост stderr (последние 4 КБ).</summary>
/// <param name="Pid">PID живого процесса.</param>
/// <param name="ExitCode">Код возврата умершего.</param>
/// <param name="Reason">Пояснение (например <c>crash</c>).</param>
/// <param name="StderrTail">Последние 4 КБ stderr.</param>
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
    [JsonIgnore]
    public override string Kind => Kinds.ProcessState;
}

/// <summary>Последнее событие сессии; после него событий нет.</summary>
public sealed record SessionEndEvent(string SessionId, long Seq, DateTime At, SessionEndReason Reason) : SessionEvent(SessionId, Seq, At)
{
    /// <inheritdoc />
    [JsonIgnore]
    public override string Kind => Kinds.SessionEnd;
}
