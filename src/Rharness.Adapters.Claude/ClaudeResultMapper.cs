using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude;

/// <summary>
/// <c>system/init</c> → данные для <c>session/start</c> (повторный init перед следующим ходом Claude Code шлёт
/// снова — игнорируется); <c>system/compact_boundary</c> → <c>compactBoundary</c> (R0.6: после <c>/compact</c>
/// и при автокомпакте); <c>result</c> → <c>usage</c> (токены хода, окно
/// контекста — из <c>modelUsage</c>) и <c>turnEnd</c>; при ошибке хода — перед ним <c>error</c> (recoverable:
/// сессия жива, человек может написать ещё). Остальные system-сообщения (thinking_tokens, notification,
/// status, api_retry) — вне модели событий сборки 1.
/// </summary>
internal static class ClaudeResultMapper
{
    public static void MapSystem(ClaudeMapping ctx, JsonElement message)
    {
        var subtype = message.String("subtype");
        if (subtype == ClaudeProtocol.Init && !ctx.State.Initialized)
        {
            MapInit(ctx, message);
        }
        else if (subtype == ClaudeProtocol.CompactBoundary)
        {
            MapCompactBoundary(ctx, message);
        }
    }

    /// <summary><c>compact_metadata</c> живого прогона 2.1.229: <c>{trigger:"manual", pre_tokens, post_tokens, duration_ms, …}</c>.</summary>
    private static void MapCompactBoundary(ClaudeMapping ctx, JsonElement message)
    {
        var metadata = message.Get("compact_metadata").GetValueOrDefault();
        ctx.State.Events.Next((seq, at) => new CompactBoundaryEvent(
            ctx.State.Events.SessionId, seq, at,
            metadata.String("trigger") == "manual" ? CompactTrigger.Manual : CompactTrigger.Auto,
            metadata.Int("pre_tokens"), metadata.Int("post_tokens"), metadata.Int("duration_ms")));
    }

    private static void MapInit(ClaudeMapping ctx, JsonElement message)
    {
        ctx.State.Initialized = true;
        var flags = message.Get("capabilities") is { ValueKind: JsonValueKind.Array } capabilities
            ? capabilities.EnumerateArray().Select(f => f.GetString() ?? string.Empty).ToArray()
            : [];
        var init = new HarnessInit(
            message.String("model") ?? string.Empty,
            ParsePermissionMode(message.String("permissionMode")),
            message.String("cwd") ?? ctx.WorkingDirectory,
            message.String("session_id") ?? string.Empty,
            message.String("claude_code_version") ?? string.Empty,
            flags);
        ctx.State.Init.TrySetResult(init);
    }

    public static void MapResult(ClaudeMapping ctx, JsonElement message)
    {
        ctx.State.ResetStreaming();
        var isError = message.Bool("is_error") ?? false;
        // прерывание видно по нашему флагу, а без него — по terminal_reason (aborted_streaming — текст, aborted_tools — инструмент; живьём 2.1.229)
        // или stop_reason "interrupted" (старые версии)
        var terminal = message.String("terminal_reason");
        var interrupted = ctx.State.InterruptRequested
            || terminal == ClaudeProtocol.AbortedStreaming
            || terminal == ClaudeProtocol.AbortedTools
            || message.String("stop_reason") == "interrupted";
        ctx.State.InterruptRequested = false;

        MapUsage(ctx, message);
        ClaudeControlMapper.CloseApprovals(ctx.State, interrupted ? ApprovalReason.Interrupted : ApprovalReason.Policy);

        var sessionId = ctx.State.Events.SessionId;
        if (isError && !interrupted)
        {
            ctx.State.Events.Next((seq, at) => new ErrorEvent(
                sessionId, seq, at, message.String("subtype"), ErrorText(message), true));
        }

        var stopReason = interrupted ? StopReason.Interrupted
            : isError ? StopReason.Error
            : message.String("stop_reason") == ClaudeProtocol.MaxTokens ? StopReason.MaxTokens
            : StopReason.EndTurn;
        var durationMs = message.Int("duration_ms") ?? 0;
        ctx.State.Events.Next((seq, at) => new TurnEndEvent(sessionId, seq, at, durationMs, stopReason));
    }

    private static void MapUsage(ClaudeMapping ctx, JsonElement message)
    {
        if (message.Get("usage") is not { ValueKind: JsonValueKind.Object } usage)
        {
            return;
        }

        var input = usage.Int("input_tokens") ?? 0;
        var output = usage.Int("output_tokens") ?? 0;
        var cacheRead = usage.Int("cache_read_input_tokens");
        var cacheWrite = usage.Int("cache_creation_input_tokens");
        // контекст следующего хода = весь вход (включая кэш) + ответ; окно — из modelUsage (в init его нет)
        var contextUsed = input + output + (cacheRead ?? 0) + (cacheWrite ?? 0);
        ctx.State.Events.Next((seq, at) => new UsageEvent(
            ctx.State.Events.SessionId, seq, at, input, output, cacheRead, cacheWrite, contextUsed, ContextWindow(message)));
    }

    private static int? ContextWindow(JsonElement message) =>
        message.Get("modelUsage") is { ValueKind: JsonValueKind.Object } perModel
            ? perModel.EnumerateObject().Select(m => m.Value.Int("contextWindow")).FirstOrDefault(w => w is not null)
            : null;

    private static string ErrorText(JsonElement message)
    {
        if (message.String("result") is { } text)
        {
            return text;
        }

        var errors = message.Get("errors").GetValueOrDefault();
        return errors.ValueKind == JsonValueKind.Array ? string.Join("; ", errors.EnumerateArray().Select(e => e.ToString())) : string.Empty;
    }

    /// <summary>Имена режимов прав из init; неизвестные (auto, dontAsk, manual в новых версиях) — как default.</summary>
    internal static PermissionMode ParsePermissionMode(string? name) => name switch
    {
        "acceptEdits" => PermissionMode.AcceptEdits,
        "plan" => PermissionMode.Plan,
        "bypassPermissions" => PermissionMode.BypassPermissions,
        _ => PermissionMode.Default,
    };
}
