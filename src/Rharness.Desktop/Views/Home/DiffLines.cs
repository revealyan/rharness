namespace Rharness.Desktop.Views.Home;

/// <summary>Вид строки диффа — цвет в блоке (DiffLineBrush).</summary>
public enum DiffLineKind { Context, Added, Removed, Hunk, Header }

/// <summary>Строка диффа для блока: номер (в своём файле — новом для контекста/добавленных, старом для удалённых; null — шапка/хунк), текст, вид.</summary>
public sealed record DiffLine(int? Number, string Text, DiffLineKind Kind);

/// <summary>
/// Unified diff строкой (событие <c>fileEdit</c>) → строки с номерами: заголовки (<c>--- +++</c>) и хунки (<c>@@ -6,7 +6,8 @@</c>)
/// разбираются, номера идут от начала хунка. Только UI-форматирование — дифф хранится и передаётся как есть.
/// </summary>
public static class DiffLinesBuilder
{
    public static IReadOnlyList<DiffLine> Parse(string? diff)
    {
        var lines = new List<DiffLine>();
        if (string.IsNullOrEmpty(diff))
        {
            return lines;
        }

        int? oldLine = null;
        int? newLine = null;
        foreach (var raw in diff.TrimEnd('\n', '\r').Split('\n'))
        {
            var text = raw.TrimEnd('\r');
            if (text.StartsWith("@@", StringComparison.Ordinal))
            {
                (oldLine, newLine) = HunkStart(text);
                lines.Add(new DiffLine(null, text, DiffLineKind.Hunk));
                continue;
            }

            if (text.StartsWith("---", StringComparison.Ordinal) || text.StartsWith("+++", StringComparison.Ordinal)
                || text.StartsWith("diff ", StringComparison.Ordinal) || text.StartsWith("index ", StringComparison.Ordinal))
            {
                lines.Add(new DiffLine(null, text, DiffLineKind.Header));
                continue;
            }

            var kind = text.StartsWith('+') ? DiffLineKind.Added
                : text.StartsWith('-') ? DiffLineKind.Removed
                : DiffLineKind.Context;
            lines.Add(new DiffLine(kind == DiffLineKind.Removed ? oldLine : newLine, text, kind));
            if (kind != DiffLineKind.Removed)
            {
                newLine = Next(newLine);
            }

            if (kind != DiffLineKind.Added)
            {
                oldLine = Next(oldLine);
            }
        }

        return lines;
    }

    private static int? Next(int? line) => line is { } value ? value + 1 : null;

    /// <summary>«@@ -6,7 +6,8 @@ …» → старая строка 6, новая 6 (без счётчика — одна строка).</summary>
    private static (int? Old, int? New) HunkStart(string header)
    {
        var parts = header.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 2 ? (Start(parts[1]), Start(parts[2])) : (null, null);

        static int? Start(string range) => int.TryParse(range.TrimStart('-', '+').Split(',')[0], out var number) ? number : null;
    }
}
