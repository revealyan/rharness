namespace Rharness.Adapters.Claude;

/// <summary>
/// Имена в потоковом протоколе Claude Code (stream-json, машинный режим). Сверено с CLI 2.1.229 живой пробой
/// и с docs/protocol.md, раздел 8; дрейф имён между версиями ловится тестами на фикстурах.
/// </summary>
internal static class ClaudeProtocol
{
    // поле type
    public const string System = "system";
    public const string Assistant = "assistant";
    public const string User = "user";
    public const string Result = "result";
    public const string StreamEvent = "stream_event";
    public const string ControlRequest = "control_request";
    public const string ControlResponse = "control_response";

    // поле subtype у system и control-запросов
    public const string Init = "init";
    public const string CompactBoundary = "compact_boundary";
    public const string CanUseTool = "can_use_tool";
    public const string Interrupt = "interrupt";
    public const string Success = "success";

    // встроенные инструменты, которые получают дополнительные события
    public const string Bash = "Bash";
    public const string Edit = "Edit";
    public const string MultiEdit = "MultiEdit";
    public const string Write = "Write";

    // блоки контента assistant-сообщения
    public const string Text = "text";
    public const string Thinking = "thinking";
    public const string ToolUse = "tool_use";
    public const string ToolResult = "tool_result";

    // stream_event → event.type / event.delta.type (флаг --include-partial-messages)
    public const string MessageStart = "message_start";
    public const string BlockStart = "content_block_start";
    public const string BlockDelta = "content_block_delta";
    public const string BlockStop = "content_block_stop";
    public const string TextDelta = "text_delta";
    public const string ThinkingDelta = "thinking_delta";

    // result
    public const string EndTurn = "end_turn";
    public const string MaxTokens = "max_tokens";
    public const string AbortedStreaming = "aborted_streaming";
    /// <summary>Прерывание во время работы инструмента (живьём 2.1.229: <c>stop_reason: "tool_use"</c>, <c>is_error: true</c>).</summary>
    public const string AbortedTools = "aborted_tools";

    /// <summary>Префикс request_id наших control-запросов (interrupt) — чтобы отличать от запросов харнеса.</summary>
    public const string RequestIdPrefix = "rharness-";
}
