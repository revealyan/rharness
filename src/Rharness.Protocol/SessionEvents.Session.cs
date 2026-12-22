using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rharness.Protocol;

/// <summary>Состояние процесса харнеса в событии <c>processState</c>.</summary>
public enum ProcessState { Running, Exited }

/// <summary>Причина конца сессии.</summary>
public enum SessionEndReason { Closed, ProcessExited, Error }

/// <summary>Почему закончился ход (<c>turnEnd</c>).</summary>
public enum StopReason { EndTurn, MaxTokens, Interrupted, Error }

/// <summary>Почему апрув закрыт без решения человека.</summary>
public enum ApprovalReason { Timeout, Policy, Interrupted }

/// <summary>Запрос прав в транскрипте (ставится одновременно с запросом <c>approval/request</c>); cap <c>approval</c>.</summary>
/// <param name="Status"><c>pending</c> → <c>resolved</c>.</param>
/// <param name="Decision">Решение человека; нет, если апрув закрыт по <see cref="Reason"/>.</param>
/// <param name="Reason"><see cref="ApprovalReason"/> — таймаут, политика или interrupt.</param>
[JsonDerivedType(typeof(ApprovalEvent), Kinds.Approval)]
public sealed record ApprovalEvent(
    string SessionId,
    long Seq,
    DateTime At,
    string ApprovalId,
    string Tool,
    JsonElement Input,
    string Description,
    ApprovalStatus Status,
    ApprovalDecision? Decision = null,
    ApprovalReason? Reason = null) : SessionEvent(SessionId, Seq, At)
{
    /// <inheritdoc />
    public override string Kind => Kinds.Approval;
}

/// <summary>Токены хода; ctx% = <c>contextUsedTokens / contextWindowTokens</c>; cap <c>usage</c>.</summary>
[JsonDerivedType(typeof(UsageEvent), Kinds.Usage)]
public sealed record UsageEvent(
    string SessionId,
    long Seq,
    DateTime At,
    int InputTokens,
    int OutputTokens,
    int? CacheReadTokens = null,
    int? CacheWriteTokens = null,
    int? ContextUsedTokens = null,
    int? ContextWindowTokens = null) : SessionEvent(SessionId, Seq, At)
{
    /// <inheritdoc />
    public override string Kind => Kinds.Usage;
}

/// <summary>Ошибка харнеса/адаптера (лимит, API); <c>recoverable: false</c> → сессия закрывается.</summary>
/// <param name="Code">Код харнеса (например <c>rate_limit</c>), не код JSON-RPC.</param>
/// <param name="Detail">Подробности сырым текстом.</param>
[JsonDerivedType(typeof(ErrorEvent), Kinds.Error)]
public sealed record ErrorEvent(
    string SessionId,
    long Seq,
    DateTime At,
    string? Code,
    string Message,
    bool Recoverable,
    string? Detail = null) : SessionEvent(SessionId, Seq, At)
{
    /// <inheritdoc />
    public override string Kind => Kinds.Error;
}
