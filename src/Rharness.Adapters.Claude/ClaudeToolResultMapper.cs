using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude;

/// <summary>
/// <c>user</c>-сообщение с блоками <c>tool_result</c> → <c>toolEnd</c>: длительность — по нашему таймингу от
/// <c>toolStart</c>, вывод режется до 1 МБ (<c>truncated</c>), exitCode — из <c>tool_use_result</c> команды.
/// Для Edit/MultiEdit/Write без ошибки перед ним идёт <c>fileEdit</c> с диффом: правка — факт, она ставится
/// только когда инструмент отчитался успехом (docs/protocol.md: Edit → toolStart, fileEdit, toolEnd).
/// </summary>
internal static class ClaudeToolResultMapper
{
    public static void MapUser(ClaudeMapping ctx, JsonElement message)
    {
        ctx.State.ResetStreaming();
        var content = message.Get("message").GetValueOrDefault().Get("content").GetValueOrDefault();
        if (content.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        var toolUseResult = message.Get("tool_use_result").GetValueOrDefault();
        foreach (var block in content.EnumerateArray())
        {
            if (block.String("type") == ClaudeProtocol.ToolResult)
            {
                MapToolResult(ctx, block, toolUseResult);
            }
        }
    }

    private static void MapToolResult(ClaudeMapping ctx, JsonElement block, JsonElement toolUseResult)
    {
        if (block.String("tool_use_id") is not { } id)
        {
            return;
        }

        var isError = block.Bool("is_error") ?? false;
        var call = ctx.State.ToolEnded(id);
        if (call is not null && !isError)
        {
            MapFileEdit(ctx, call, id);
        }

        var output = TextLimits.Truncate(block.Get("content").GetValueOrDefault().ContentText(), TextLimits.MaxToolOutputChars, out var truncated);
        var durationMs = call is null ? 0 : (int)Math.Clamp((DateTime.UtcNow - call.StartedAt).TotalMilliseconds, 0, int.MaxValue);
        var exitCode = call?.Name == ClaudeProtocol.Bash ? toolUseResult.Int("exitCode") : null;
        ctx.State.Events.Next((seq, at) => new ToolEndEvent(
            ctx.State.Events.SessionId, seq, at, id, output, isError, durationMs, exitCode, truncated ? true : null));
    }

    private static void MapFileEdit(ClaudeMapping ctx, ToolCall call, string id)
    {
        if (call.Input.String("file_path") is not { } file)
        {
            return;
        }

        var path = RelativePath(ctx, file);
        var diff = call.Name switch
        {
            ClaudeProtocol.Edit when call.Input.String("old_string") is { } old && call.Input.String("new_string") is { } replacement =>
                LineDiff.Replace(path, old, replacement),
            ClaudeProtocol.MultiEdit => LineDiff.Hunks(path, Edits(call.Input)),
            ClaudeProtocol.Write when call.Input.String("content") is { } content => LineDiff.Added(path, content),
            _ => null,
        };
        if (diff is null)
        {
            return;
        }

        ctx.State.Events.Next((seq, at) => new FileEditEvent(ctx.State.Events.SessionId, seq, at, id, path, diff.AddLines, diff.DelLines, diff.Diff));
    }

    private static List<(string Old, string New)> Edits(JsonElement input) =>
        input.Get("edits").GetValueOrDefault() is { ValueKind: JsonValueKind.Array } edits
            ? edits.EnumerateArray()
                .Select(e => (e.String("old_string") ?? string.Empty, e.String("new_string") ?? string.Empty))
                .ToList()
            : [];

    /// <summary>Путь правки — относительный папке проекта, если файл внутри неё; иначе как пришло.</summary>
    private static string RelativePath(ClaudeMapping ctx, string path)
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
