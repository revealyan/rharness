using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Codex;

/// <summary>
/// Элементы хода (docs/protocol.md, раздел 4 и 8): <c>item/started</c> → <c>toolStart</c> для команд, правок, MCP и поиска
/// (+ <c>command</c> для команды); <c>item/completed</c> → <c>toolEnd</c>, для правок — перед ним <c>fileEdit</c> по каждому
/// файлу (дифф и счётчики ±; факт — только при статусе completed); <c>item/agentMessage/delta</c> → <c>textDelta</c>,
/// <c>item/reasoning/*</c> → <c>thinkingDelta</c>; полный текст в item/completed не дублирует дельты.
/// </summary>
internal static class CodexItemMapper
{
    /// <summary>Аргументы инструмента, когда их нет: пустой объект, а не Undefined (такой элемент не сериализуется).</summary>
    internal static readonly JsonElement EmptyInput = JsonDocument.Parse("{}").RootElement.Clone();

    public static void TextDelta(CodexMapping ctx, JsonElement json)
    {
        var state = ctx.State;
        var parameters = json.Get("params").GetValueOrDefault();
        if (parameters.String("itemId") is { } itemId && itemId != state.StreamingItemId)
        {
            state.BeginStreaming(itemId);
        }

        if (parameters.String("delta") is { Length: > 0 } text)
        {
            state.MarkTextDelta();
            state.Events.Next((seq, at) => new TextDeltaEvent(state.Events.SessionId, seq, at, text));
        }
    }

    public static void ThinkingDelta(CodexMapping ctx, JsonElement json)
    {
        var state = ctx.State;
        var parameters = json.Get("params").GetValueOrDefault();
        if (parameters.String("itemId") is { } itemId && itemId != state.StreamingItemId)
        {
            state.BeginStreaming(itemId);
            state.ItemStarted(itemId);
        }

        if (parameters.String("delta") is { Length: > 0 } text)
        {
            state.MarkThinkingDelta();
            state.Events.Next((seq, at) => new ThinkingDeltaEvent(state.Events.SessionId, seq, at, text));
        }
    }

    public static void Started(CodexMapping ctx, JsonElement json)
    {
        var item = json.Get("params").GetValueOrDefault().Get("item").GetValueOrDefault();
        if (item.String("id") is not { } id)
        {
            return;
        }

        switch (item.String("type"))
        {
            case CodexProtocol.AgentMessage:
                ctx.State.BeginStreaming(id);
                break;
            case CodexProtocol.Reasoning:
                ctx.State.BeginStreaming(id);
                ctx.State.ItemStarted(id);
                break;
            case CodexProtocol.CommandExecution:
                ToolStart(ctx, id, "shell", ShellInput(item));
                if (item.String("command") is { } command)
                {
                    var cwd = item.String("cwd") is { } dir && !string.Equals(dir, ctx.WorkingDirectory, StringComparison.OrdinalIgnoreCase) ? dir : null;
                    ctx.State.Events.Next((seq, at) => new CommandEvent(ctx.State.Events.SessionId, seq, at, id, command, cwd));
                }

                break;
            case CodexProtocol.FileChange:
                ToolStart(ctx, id, "apply_patch", Input(("changes", item.Get("changes"))));
                ctx.State.RememberItem(id, item); // состав правок понадобится запросу прав (в нём только itemId)
                break;
            case CodexProtocol.McpToolCall:
                // аргументы вызова — сами аргументы инструмента, как у Claude (tool_use.input), без обёртки «arguments»
                ToolStart(ctx, id, (item.String("server") ?? "mcp") + "/" + (item.String("tool") ?? "tool"),
                    item.Get("arguments") is { ValueKind: JsonValueKind.Object } arguments ? arguments.Clone() : EmptyInput);
                break;
            case CodexProtocol.WebSearch:
                ToolStart(ctx, id, "web_search", Input(("query", item.Get("query")), ("action", item.Get("action"))));
                break;
        }
    }

    public static void Completed(CodexMapping ctx, JsonElement json)
    {
        var state = ctx.State;
        var item = json.Get("params").GetValueOrDefault().Get("item").GetValueOrDefault();
        if (item.String("id") is not { } id)
        {
            return;
        }

        var status = item.String("status");
        var isError = status is CodexProtocol.Failed or CodexProtocol.Declined;
        switch (item.String("type"))
        {
            case CodexProtocol.AgentMessage when id == state.StreamingItemId && !state.SawTextDelta && item.String("text") is { Length: > 0 } text:
                state.Events.Next((seq, at) => new TextDeltaEvent(state.Events.SessionId, seq, at, text));
                break;
            case CodexProtocol.Reasoning when id == state.StreamingItemId:
                WholeThinking(ctx, string.Join("\n", item.Items("summary").Concat(item.Items("content"))
                    .Select(e => e.GetString() ?? string.Empty).Where(t => t.Length > 0)));
                state.Events.Next((seq, at) => new ThinkingEndEvent(state.Events.SessionId, seq, at, state.ItemDuration(id)));
                break;
            case CodexProtocol.CommandExecution:
                var output = TextLimits.Truncate(item.String("aggregatedOutput") ?? string.Empty, TextLimits.MaxToolOutputChars, out var truncated);
                ToolEnd(ctx, id, output, isError, item.Int("durationMs") ?? state.ItemDuration(id), item.Int("exitCode"), truncated);
                break;
            case CodexProtocol.FileChange:
                ctx.State.ForgetItem(id);
                if (!isError)
                {
                    CodexFileEdits.FileEdits(ctx, id, item);
                }

                ToolEnd(ctx, id, "apply_patch: " + (status ?? string.Empty), isError, state.ItemDuration(id), null, false);
                break;
            case CodexProtocol.McpToolCall:
                ToolEnd(ctx, id, ResultText(item.Get("result").GetValueOrDefault()), isError || item.Get("error") is not null, item.Int("durationMs") ?? state.ItemDuration(id), null, false);
                break;
            case CodexProtocol.WebSearch:
                ToolEnd(ctx, id, item.String("query") ?? string.Empty, isError, state.ItemDuration(id), null, false);
                break;
            case CodexProtocol.ContextCompaction:
                state.Events.Next((seq, at) => new CompactBoundaryEvent(state.Events.SessionId, seq, at, CompactTrigger.Auto));
                break;
        }
    }

    private static void ToolStart(CodexMapping ctx, string id, string name, JsonElement input)
    {
        var detached = input.Clone();
        ctx.State.ToolStarted(id, name);
        ctx.State.ItemStarted(id);
        ctx.State.Events.Next((seq, at) => new ToolStartEvent(ctx.State.Events.SessionId, seq, at, id, name, detached));
    }

    private static void ToolEnd(CodexMapping ctx, string id, string output, bool isError, int durationMs, int? exitCode, bool truncated) =>
        ctx.State.Events.Next((seq, at) => new ToolEndEvent(ctx.State.Events.SessionId, seq, at, id, output, isError, durationMs, exitCode, truncated ? true : null));

    private static JsonElement ShellInput(JsonElement item) => Input(("command", item.Get("command")), ("cwd", item.Get("cwd")));

    /// <summary>Объект из пар (имя, значение-как-есть): отсутствующее поле пропускается.</summary>
    private static JsonElement Input(params (string Name, JsonElement? Value)[] fields) => CodexJson.Input(fields);

    /// <summary>Результат MCP-вызова: строка или объект с <c>content</c> (текстовые блоки).</summary>
    private static string ResultText(JsonElement result)
    {
        if (result.ValueKind == JsonValueKind.String)
        {
            return result.GetString() ?? string.Empty;
        }

        var content = result.Get("content").GetValueOrDefault();
        return content.ValueKind == JsonValueKind.Undefined ? result.ToString() : content.ContentText();
    }

    private static void WholeThinking(CodexMapping ctx, string text)
    {
        if (ctx.State.SawThinkingDelta || text.Length == 0)
        {
            return;
        }

        // дельт не было (summary целиком) — ставим куском, длительность не измерить
        ctx.State.Events.Next((seq, at) => new ThinkingDeltaEvent(ctx.State.Events.SessionId, seq, at, text));
    }
}
