using Rharness.Protocol;
using ProtocolDiffLineKind = Rharness.Protocol.DiffLineKind;
namespace Rharness.Desktop.Views.Home;

/// <summary>Вид строки диффа — цвет текста и фон строки в блоке (DiffLineBrush / DiffLineBackground).</summary>
public enum DiffLineKind { Context, Added, Removed }

/// <summary>Строка диффа для блока: номер (в своём файле — новом для контекста/добавленных, старом для удалённых), текст, вид.</summary>
public sealed record DiffLine(int Number, string Text, DiffLineKind Kind);

/// <summary>
/// Unified diff строкой (событие <c>fileEdit</c>) → строки с номерами. Заголовки (<c>--- +++</c>, <c>diff</c>, <c>index</c>) и хунки
/// (<c>@@ -6,7 +6,8 @@</c>) только разбираются для нумерации — в блок не выводятся (кадр H: только код с номерами). Строки без номера
/// (до первого хунка) пропускаются. Только UI-форматирование — дифф хранится и передаётся как есть.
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
                continue;
            }

            if (text.StartsWith("---", StringComparison.Ordinal) || text.StartsWith("+++", StringComparison.Ordinal)
                || text.StartsWith("diff ", StringComparison.Ordinal) || text.StartsWith("index ", StringComparison.Ordinal))
            {
                continue;
            }

            var kind = text.StartsWith('+') ? DiffLineKind.Added
                : text.StartsWith('-') ? DiffLineKind.Removed
                : DiffLineKind.Context;
            var number = kind == DiffLineKind.Removed ? oldLine : newLine;
            if (number is { } value)
            {
                lines.Add(new DiffLine(value, text, kind));
            }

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

    /// <summary>
    /// Структурированный дифф (<see cref="FileDiff"/>[] из <c>git/diff</c> / <c>git/show</c>) → те же строки с номерами, что даёт
    /// <see cref="Parse"/> для строки события <c>fileEdit</c>: маркер <c>+ -</c> возвращается в текст, номер — новый для
    /// контекста/добавленных, старый для удалённых. Заголовки файлов не выводятся (панель Git рисует их сама над блоком).
    /// </summary>
    public static IReadOnlyList<DiffLine> FromFileDiffs(IReadOnlyList<FileDiff>? files)
    {
        var lines = new List<DiffLine>();
        if (files is null)
        {
            return lines;
        }

        foreach (var line in files.SelectMany(file => file.Hunks).SelectMany(hunk => hunk.Lines))
        {
            var kind = line.Kind switch
            {
                ProtocolDiffLineKind.Add => DiffLineKind.Added,
                ProtocolDiffLineKind.Del => DiffLineKind.Removed,
                _ => DiffLineKind.Context, // контекст и «нет перевода строки в конце файла» — как контекст
            };
            var number = kind == DiffLineKind.Removed ? line.OldNumber : line.NewNumber;
            if (number is { } value)
            {
                lines.Add(new DiffLine(value, Marker(line.Kind) + line.Text, kind));
            }
        }

        return lines;
    }

    private static string Marker(ProtocolDiffLineKind kind) => kind switch
    {
        ProtocolDiffLineKind.Add => "+",
        ProtocolDiffLineKind.Del => "-",
        _ => " ",
    };

    /// <summary>«@@ -6,7 +6,8 @@ …» → старая строка 6, новая 6 (без счётчика — одна строка).</summary>
    private static (int? Old, int? New) HunkStart(string header)
    {
        var parts = header.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 2 ? (Start(parts[1]), Start(parts[2])) : (null, null);

        static int? Start(string range) => int.TryParse(range.TrimStart('-', '+').Split(',')[0], out var number) ? number : null;
    }
}
