using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Codex;

/// <summary>
/// Ответ <c>thread/start</c> / <c>thread/resume</c> → init (модель, права, cwd, id нити; первый промпт уходит следом);
/// <c>turn/started</c> запоминает id хода для interrupt; <c>turn/completed</c> → <c>turnEnd</c> (failed — перед ним
/// <c>error</c>, recoverable: сессия жива); <c>thread/tokenUsage/updated</c> → <c>usage</c> (последний ответ модели,
/// окно — <c>modelContextWindow</c>); <c>error</c> → <c>error</c>.
/// </summary>
internal static class CodexTurnMapper
{
    public static async Task ThreadReady(CodexMapping ctx, JsonElement result)
    {
        var state = ctx.State;
        var thread = result.Get("thread").GetValueOrDefault();
        var threadId = thread.String("id")
            ?? throw new HarnessStartException("Codex не вернул id нити в ответе thread/start.");
        state.ThreadId = threadId;
        var sandboxType = result.Get("sandbox").GetValueOrDefault().String("type");
        var init = new HarnessInit(
            result.String("model") ?? thread.String("model") ?? string.Empty,
            CodexPermissionMode.FromCodex(result.String("approvalPolicy"), sandboxType),
            result.String("cwd") ?? thread.String("cwd") ?? ctx.WorkingDirectory,
            threadId,
            thread.String("cliVersion") ?? string.Empty,
            []);
        state.Init.TrySetResult(init);

        // промпт спеки запуска — первым ходом, теперь id нити известен
        if (ctx.FirstInput is { } input)
        {
            ctx.FirstInput = null;
            await ctx.SendAsync(CodexFrames.TurnStart(ctx.NextId(), threadId, input));
        }
    }

    public static void TurnStarted(CodexMapping ctx, JsonElement json)
    {
        var turn = json.Get("params").GetValueOrDefault().Get("turn").GetValueOrDefault();
        if (turn.String("id") is { } turnId)
        {
            ctx.State.TurnId = turnId;
        }
    }

    public static void TurnCompleted(CodexMapping ctx, JsonElement json)
    {
        var state = ctx.State;
        var turn = json.Get("params").GetValueOrDefault().Get("turn").GetValueOrDefault();
        var status = turn.String("status");
        var interrupted = state.InterruptRequested || status == CodexProtocol.Interrupted;
        state.InterruptRequested = false;
        state.TurnId = null;
        CodexApprovals.CloseApprovals(state, interrupted ? ApprovalReason.Interrupted : ApprovalReason.Policy);

        if (status == CodexProtocol.Failed && !interrupted)
        {
            var error = turn.Get("error").GetValueOrDefault();
            var info = error.Get("codexErrorInfo").GetValueOrDefault();
            state.Events.Next((seq, at) => new ErrorEvent(
                state.Events.SessionId, seq, at,
                ErrorCode(info),
                error.String("message") ?? "ход не удался",
                true,
                error.String("additionalDetails")));
        }

        var stopReason = interrupted ? StopReason.Interrupted
            : status == CodexProtocol.Failed ? StopReason.Error
            : StopReason.EndTurn;
        var durationMs = turn.Int("durationMs") ?? 0;
        state.Events.Next((seq, at) => new TurnEndEvent(state.Events.SessionId, seq, at, durationMs, stopReason));
    }

    /// <summary><c>tokenUsage.last</c> — usage последнего ответа модели; <c>inputTokens</c> у OpenAI уже включает кэш.</summary>
    public static void Usage(CodexMapping ctx, JsonElement json)
    {
        var usage = json.Get("params").GetValueOrDefault().Get("tokenUsage").GetValueOrDefault();
        var last = usage.Get("last").GetValueOrDefault();
        if (last.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var input = last.Int("inputTokens") ?? 0;
        var output = last.Int("outputTokens") ?? 0;
        var cached = last.Int("cachedInputTokens");
        var cacheWrite = last.Int("cacheWriteInputTokens") is { } w && w > 0 ? (int?)w : null;
        var window = usage.Int("modelContextWindow");
        ctx.State.Events.Next((seq, at) => new UsageEvent(
            ctx.State.Events.SessionId, seq, at, input, output, cached, cacheWrite, input + output, window));
    }

    public static void Error(CodexMapping ctx, JsonElement json)
    {
        var error = json.Get("params").GetValueOrDefault().Get("error").GetValueOrDefault();
        var info = error.Get("codexErrorInfo").GetValueOrDefault();
        ctx.State.Events.Next((seq, at) => new ErrorEvent(
            ctx.State.Events.SessionId, seq, at,
            ErrorCode(info),
            error.String("message") ?? "ошибка Codex",
            true,
            error.String("additionalDetails")));
    }

    /// <summary><c>codexErrorInfo</c>: имя варианта строкой (<c>usageLimitExceeded</c>) или объект <c>{"httpConnectionFailed": {…}}</c> — берём имя варианта.</summary>
    internal static string ErrorCode(JsonElement info) => info.ValueKind switch
    {
        JsonValueKind.String => info.GetString() ?? string.Empty,
        JsonValueKind.Object => info.EnumerateObject().Select(p => p.Name).FirstOrDefault() ?? string.Empty,
        _ => string.Empty,
    };
}
