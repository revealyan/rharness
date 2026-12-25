using System.Text;

namespace Rharness.Adapters;

/// <summary>
/// Простейший unified diff для правок, которые харнес присылает как «старый текст → новый текст»
/// (Edit, MultiEdit, Write): заголовки a/b, по одному hunk на замену; общие строки в начале и в конце
/// замены в hunk не входят. Номера строк харнес не сообщает, поэтому hunk считается с первой строки файла.
/// </summary>
public static class LineDiff
{
    public sealed record Result(int AddLines, int DelLines, string Diff);

    /// <summary>Одна замена (Edit: old_string → new_string).</summary>
    public static Result Replace(string path, string oldText, string newText) => Hunks(path, [(oldText, newText)]);

    /// <summary>Несколько замен в одном файле (MultiEdit) — по hunk на замену.</summary>
    public static Result Hunks(string path, IReadOnlyList<(string Old, string New)> edits)
    {
        var builder = new StringBuilder();
        builder.Append(Header("a/" + path, "b/" + path));
        var add = 0;
        var del = 0;
        foreach (var (oldText, newText) in edits)
        {
            var (oldLines, newLines) = Middle(oldText, newText);
            if (oldLines.Count == 0 && newLines.Count == 0)
            {
                continue;
            }

            add += newLines.Count;
            del += oldLines.Count;
            builder.Append("@@ -1,").Append(oldLines.Count).Append(" +1,").Append(newLines.Count).Append(" @@\n");
            builder.Append(Joined('-', oldLines));
            builder.Append(Joined('+', newLines));
        }

        return new Result(add, del, builder.ToString());
    }

    /// <summary>Новый файл целиком (Write): старого содержимого харнес не присылает.</summary>
    public static Result Added(string path, string content)
    {
        var lines = Split(content);
        var builder = new StringBuilder();
        builder.Append(Header("/dev/null", "b/" + path));
        if (lines.Count > 0)
        {
            builder.Append("@@ -0,0 +1,").Append(lines.Count).Append(" @@\n");
            builder.Append(Joined('+', lines));
        }

        return new Result(lines.Count, 0, builder.ToString());
    }

    /// <summary>Средняя часть замены: всё, что не входит в общий префикс и общий суффикс по строкам.</summary>
    private static (List<string> Old, List<string> New) Middle(string oldText, string newText)
    {
        var oldLines = Split(oldText);
        var newLines = Split(newText);
        var prefix = 0;
        while (prefix < oldLines.Count && prefix < newLines.Count && oldLines[prefix] == newLines[prefix])
        {
            prefix++;
        }

        var suffix = 0;
        while (suffix < oldLines.Count - prefix && suffix < newLines.Count - prefix
               && oldLines[^(suffix + 1)] == newLines[^(suffix + 1)])
        {
            suffix++;
        }

        return (oldLines.GetRange(prefix, oldLines.Count - prefix - suffix), newLines.GetRange(prefix, newLines.Count - prefix - suffix));
    }

    private static List<string> Split(string text)
    {
        if (text.Length == 0)
        {
            return [];
        }

        var lines = text.Replace("\r\n", "\n").Split('\n');
        if (lines[^1].Length == 0)
        {
            lines = lines[..^1];
        }

        return [.. lines];
    }

    private static string Joined(char prefix, List<string> lines)
    {
        var builder = new StringBuilder();
        foreach (var line in lines)
        {
            builder.Append(prefix).Append(line).Append('\n');
        }

        return builder.ToString();
    }

    private static string Header(string oldHeader, string newHeader) => "--- " + oldHeader + "\n+++ " + newHeader + "\n";
}
