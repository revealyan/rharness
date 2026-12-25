namespace Rharness.Adapters;

/// <summary>
/// Процесс харнеса умер (или не смог запуститься), не прислав init. Супервизор превращает её в
/// <c>HARNESS_START_FAILED {exitCode?, stderrTail}</c> (docs/protocol.md, раздел 6).
/// </summary>
public sealed class HarnessStartException : Exception
{
    /// <param name="message">Короткое описание для лога.</param>
    /// <param name="exitCode">Код выхода, если процесс успел запуститься.</param>
    /// <param name="stderrTail">Последние 4 КБ stderr.</param>
    public HarnessStartException(string message, int? exitCode = null, string? stderrTail = null)
        : base(message)
    {
        ExitCode = exitCode;
        StderrTail = stderrTail;
    }

    public int? ExitCode { get; }

    public string? StderrTail { get; }
}
