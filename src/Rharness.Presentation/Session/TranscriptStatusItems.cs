namespace Rharness.Presentation.Session;

/// <summary>Ошибка харнеса/адаптера из события <c>error</c> (лимит, API); <see cref="Recoverable"/> false — сессия закрывается.</summary>
public sealed class ErrorItem(string? code, string message, bool recoverable, string? detail, DateTime at) : TranscriptItem(at)
{
    public string? Code { get; } = code;

    public string Message { get; } = message;

    public bool Recoverable { get; } = recoverable;

    public string? Detail { get; } = detail;

    /// <summary>«rate_limit: 429 from API» · «429 from API».</summary>
    public string Title => Code is { } code ? $"{code}: {Message}" : Message;

    /// <summary>«Можно продолжать» · «Сессия закрыта».</summary>
    public string Hint => Recoverable ? "Можно продолжать" : "Сессия закрыта";
}

/// <summary>
/// Карточка в транскрипте «процесс харнеса умер» — по <c>processState exited</c> (раздел 4): код, причина, хвост stderr
/// и «Перезапустить» (в сборке 1 — новая сессия с чистым контекстом в том же проекте, resume нет — АДР-002).
/// </summary>
public sealed class ProcessExitedItem(int? exitCode, string? reason, string? stderrTail, RharnessCommand restart, DateTime at) : TranscriptItem(at)
{
    public int? ExitCode { get; } = exitCode;

    public string? Reason { get; } = reason;

    public string? StderrTail { get; } = stderrTail;

    /// <summary>«Перезапустить» — та же команда, что в карточке «Процесс».</summary>
    public RharnessCommand RestartCommand { get; } = restart;

    /// <summary>«Процесс харнеса умер (код 1) — crash».</summary>
    public string Title => "Процесс харнеса умер" + (ExitCode is { } code ? $" (код {code})" : string.Empty) + (Reason is { } reason ? $" — {reason}" : string.Empty);
}
