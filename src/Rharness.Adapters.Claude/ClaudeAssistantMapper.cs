using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude;

/// <summary>
/// <c>assistant</c>-сообщения и <c>stream_event</c>: текст и размышление уходят дельтами — посимвольно при
/// <c>--include-partial-messages</c>, целым блоком без него; полный блок после дельт в канал не дублируется.
/// <c>tool_use</c> → <c>toolStart</c>, для Bash ещё <c>command</c> (docs/protocol.md, раздел 4 и 8).
/// </summary>
internal static class ClaudeAssistantMapper
{
    /// <summary>Аргументы инструмента, когда их нет: пустой объект, а не Undefined (такой элемент не сериализуется).</summary>
    internal static readonly JsonElement EmptyInput = JsonDocument.Parse("{}").RootElement.Clone();

    public static void MapStreamEvent(ClaudeMapping ctx, JsonElement message)
    {
        if (message.Get("event") is not { } evt)
        {
            return;
        }

        var index = evt.Int("index");
        switch (evt.String("type"))
        {
            case ClaudeProtocol.MessageStart:
                ctx.State.ResetStreaming();
                break;
            case ClaudeProtocol.BlockStart when index is { } i && BlockIs(evt, ClaudeProtocol.Thinking):
                ctx.State.ThinkingStarted(i, DateTime.UtcNow);
                break;
            case ClaudeProtocol.BlockDelta when evt.Get("delta") is { } delta:
                MapDelta(ctx, delta);
                break;
            case ClaudeProtocol.BlockStop when index is { } i && ctx.State.ThinkingEnded(i, out var startedAt):
                EmitThinkingEnd(ctx, startedAt, DateTime.UtcNow);
                break;
        }
    }

    public static void MapAssistant(ClaudeMapping ctx, JsonElement message)
    {
        var content = message.Get("message").GetValueOrDefault().Get("content").GetValueOrDefault();
        if (content.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var block in content.EnumerateArray())
        {
            switch (block.String("type"))
            {
                case ClaudeProtocol.Text when !ctx.State.SawTextDelta && block.String("text") is { Length: > 0 } text:
                    ctx.State.Events.Next((seq, at) => new TextDeltaEvent(ctx.State.Events.SessionId, seq, at, text));
                    break;
                case ClaudeProtocol.Thinking when !ctx.State.SawThinkingDelta:
                    MapWholeThinking(ctx, block.String("thinking"));
                    break;
                case ClaudeProtocol.ToolUse:
                    MapToolUse(ctx, block);
                    break;
            }
        }
    }

    private static void MapWholeThinking(ClaudeMapping ctx, string? thinking)
    {
        var text = thinking ?? string.Empty;
        ctx.State.Events.Next((seq, at) => new ThinkingDeltaEvent(ctx.State.Events.SessionId, seq, at, text));
        // Целый блок приходит уже закончившимся — длительность не измерить, она известна только при стриминге.
        EmitThinkingEnd(ctx, DateTime.UtcNow, DateTime.UtcNow);
    }

    private static void MapDelta(ClaudeMapping ctx, JsonElement delta)
    {
        var sessionId = ctx.State.Events.SessionId;
        switch (delta.String("type"))
        {
            case ClaudeProtocol.TextDelta when delta.String("text") is { Length: > 0 } text:
                ctx.State.MarkTextDelta();
                ctx.State.Events.Next((seq, at) => new TextDeltaEvent(sessionId, seq, at, text));
                break;
            case ClaudeProtocol.ThinkingDelta when delta.String("thinking") is { Length: > 0 } thinking:
                ctx.State.MarkThinkingDelta();
                ctx.State.Events.Next((seq, at) => new ThinkingDeltaEvent(sessionId, seq, at, thinking));
                break;
        }
    }

    private static void MapToolUse(ClaudeMapping ctx, JsonElement block)
    {
        if (block.String("id") is not { } id || block.String("name") is not { } name)
        {
            return;
        }

        var input = block.Get("input") is { ValueKind: JsonValueKind.Object } o ? o : EmptyInput;
        ctx.State.ToolStarted(id, name, input);
        var sessionId = ctx.State.Events.SessionId;
        ctx.State.Events.Next((seq, at) => new ToolStartEvent(sessionId, seq, at, id, name, input.Clone()));
        if (name == ClaudeProtocol.Bash && input.String("command") is { } command)
        {
            var cwd = OtherDirectory(ctx, input.String("cwd"));
            ctx.State.Events.Next((seq, at) => new CommandEvent(sessionId, seq, at, id, command, cwd));
        }
    }

    private static string? OtherDirectory(ClaudeMapping ctx, string? cwd)
    {
        if (cwd is null || string.Equals(cwd, ctx.WorkingDirectory, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return cwd;
    }

    private static bool BlockIs(JsonElement evt, string type) =>
        evt.Get("content_block") is { } block && block.String("type") == type;

    private static void EmitThinkingEnd(ClaudeMapping ctx, DateTime startedAt, DateTime endedAt)
    {
        var duration = (int)Math.Clamp((endedAt - startedAt).TotalMilliseconds, 0, int.MaxValue);
        ctx.State.Events.Next((seq, at) => new ThinkingEndEvent(ctx.State.Events.SessionId, seq, at, duration));
    }
}
