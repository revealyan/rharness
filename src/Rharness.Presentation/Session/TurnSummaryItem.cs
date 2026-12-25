using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Итог хода — по <c>turnEnd</c> (одно <c>sendMessage</c> → один ход): время, причина остановки, токены из <c>usage</c>,
/// файлы ± из <c>fileEdit</c> этого хода. В сборке 1 — только данные в строке; итог стори (файлы, коммиты) — v1.
/// </summary>
public sealed class TurnSummaryItem : TranscriptItem
{
    public TurnSummaryItem(int durationMs, StopReason stopReason, int? inputTokens, int? outputTokens, int fileCount, int addLines, int delLines, DateTime at)
        : base(at)
    {
        DurationMs = durationMs;
        StopReason = stopReason;
        InputTokens = inputTokens;
        OutputTokens = outputTokens;
        FileCount = fileCount;
        AddLines = addLines;
        DelLines = delLines;
    }

    public int DurationMs { get; }

    public StopReason StopReason { get; }

    public int? InputTokens { get; }

    public int? OutputTokens { get; }

    public int FileCount { get; }

    public int AddLines { get; }

    public int DelLines { get; }

    public string DurationText => Formatting.Duration(DurationMs);

    /// <summary>«готово» · «лимит токенов» · «прервано» · «ошибка».</summary>
    public string StopReasonText => StopReason switch
    {
        StopReason.EndTurn => "готово",
        StopReason.MaxTokens => "лимит токенов",
        StopReason.Interrupted => "прервано",
        _ => "ошибка",
    };

    /// <summary>«Ход: 32 с · готово · 1 200 вх / 340 исх · 2 файла +3 −1».</summary>
    public string Summary
    {
        get
        {
            var text = $"Ход: {DurationText} · {StopReasonText}";
            if (InputTokens is { } input && OutputTokens is { } output)
            {
                text += $" · {Formatting.Tokens(input)} вх / {Formatting.Tokens(output)} исх";
            }

            return FileCount == 0 ? text : text + $" · {Formatting.Count(FileCount, "файл", "файла", "файлов")} +{AddLines} −{DelLines}";
        }
    }
}
