using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Codex;

/// <summary>
/// Элемент <c>fileChange</c> → события <c>fileEdit</c> по каждому файлу. Codex кладёт в <c>diff</c> изменения
/// (<c>changes[]</c>): для <c>update</c> — готовый unified diff (возможен хвост «Moved to: …» — отбрасываем), для
/// <c>add</c> — весь новый файл, для <c>delete</c> — весь старый: из них собираем diff сами (<see cref="LineDiff"/>),
/// чтобы оболочка видела одну форму. Путь — относительный папке проекта.
/// </summary>
internal static class CodexFileEdits
{
    private const string MovedSuffix = "\n\nMoved to: ";

    public static void FileEdits(CodexMapping ctx, string toolCallId, JsonElement item)
    {
        foreach (var change in item.Items("changes"))
        {
            if (change.String("path") is not { } path || change.String("diff") is not { } diff)
            {
                continue;
            }

            LineDiff.Result result;
            switch (change.String("kind"))
            {
                case "add":
                    result = LineDiff.Added(path, diff);
                    break;
                case "delete":
                    result = Removed(path, diff);
                    break;
                default:
                    result = Update(path, diff);
                    break;
            }

            ctx.State.Events.Next((seq, at) => new FileEditEvent(
                ctx.State.Events.SessionId, seq, at, toolCallId, RelativePath(ctx, path), result.AddLines, result.DelLines, result.Diff));
        }
    }

    /// <summary>Счётчики ± по хункам чужого unified diff (заголовки <c>--- a/…</c> / <c>+++ b/…</c> — как есть).</summary>
    private static LineDiff.Result Update(string path, string diff)
    {
        var movedAt = diff.LastIndexOf(MovedSuffix, StringComparison.Ordinal);
        var body = movedAt < 0 ? diff : diff[..movedAt] + "\n";
        var parsed = UnifiedDiff.Parse(body);
        return new LineDiff.Result(parsed.Additions, parsed.Deletions, body);
    }

    private static LineDiff.Result Removed(string path, string content)
    {
        var lines = SplitLines(content);
        var body = string.Join("\n", lines.Select(line => "-" + line));
        var diff = $"--- a/{path}\n+++ /dev/null\n@@ -1,{lines.Count} +0,0 @@\n{body}\n";
        return new LineDiff.Result(0, lines.Count, diff);
    }

    private static List<string> SplitLines(string text)
    {
        var normalized = text.Replace("\r\n", "\n");
        var lines = normalized.Split('\n').ToList();
        if (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1); // хвостовой перевод строки — не строка
        }

        return lines;
    }

    /// <summary>Путь правки — относительный папке проекта, если файл внутри неё; иначе как пришло.</summary>
    private static string RelativePath(CodexMapping ctx, string path)
    {
        try
        {
            var root = Path.GetFullPath(ctx.WorkingDirectory);
            var full = Path.GetFullPath(path, root);
            var inside = full.StartsWith(root.TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            return inside ? Path.GetRelativePath(root, full).Replace('\\', '/') : path;
        }
        catch (Exception ex) when (ex is ArgumentException or PathTooLongException or NotSupportedException)
        {
            return path;
        }
    }
}
