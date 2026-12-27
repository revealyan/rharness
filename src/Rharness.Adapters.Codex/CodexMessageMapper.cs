using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Codex;

/// <summary>
/// Диспетчер: разобранная строка stdout app-server → по форме объекта. Есть <c>id</c> и <c>method</c> — запрос харнеса
/// к нам (права); только <c>id</c> — ответ на наш запрос; только <c>method</c> — уведомление. Битая строка → событие
/// <c>error</c> без падения потока; неизвестный метод (новая версия харнеса) — молча пропускается.
/// </summary>
internal static class CodexMessageMapper
{
    public static async Task MapAsync(CodexMapping ctx, HarnessMessage message)
    {
        if (!message.IsJson)
        {
            MapMalformed(ctx, message);
            return;
        }

        var json = message.Json;
        var hasId = json.Get("id") is not null;
        var method = json.String("method");
        if (hasId && method is not null)
        {
            await CodexApprovals.HandleRequestAsync(ctx, json);
            return;
        }

        if (hasId)
        {
            await MapResponseAsync(ctx, json);
            return;
        }

        switch (method)
        {
            case CodexProtocol.TurnStarted:
                CodexTurnMapper.TurnStarted(ctx, json);
                break;
            case CodexProtocol.TurnCompleted:
                CodexTurnMapper.TurnCompleted(ctx, json);
                break;
            case CodexProtocol.TokenUsageUpdated:
                CodexTurnMapper.Usage(ctx, json);
                break;
            case CodexProtocol.Error:
                CodexTurnMapper.Error(ctx, json);
                break;
            case CodexProtocol.ItemStarted:
                CodexItemMapper.Started(ctx, json);
                break;
            case CodexProtocol.ItemCompleted:
                CodexItemMapper.Completed(ctx, json);
                break;
            case CodexProtocol.AgentMessageDelta:
                CodexItemMapper.TextDelta(ctx, json);
                break;
            case CodexProtocol.ReasoningSummaryDelta or CodexProtocol.ReasoningTextDelta:
                CodexItemMapper.ThinkingDelta(ctx, json);
                break;
            case CodexProtocol.ServerRequestResolved:
                CodexApprovals.ServerResolved(ctx, json);
                break;
        }
    }

    /// <summary>Ответ на наш запрос: thread/start (resume) — init; прочие (turn/start, interrupt) — только ошибки.</summary>
    private static async Task MapResponseAsync(CodexMapping ctx, JsonElement json)
    {
        var state = ctx.State;
        var isThread = json.Get("id") is { } id && state.ThreadRequestId is { } expected && id.ToString() == expected.ToString();
        if (json.Get("error") is { ValueKind: JsonValueKind.Object } error)
        {
            var text = error.String("message") ?? error.ToString();
            if (isThread)
            {
                // нить не создана — сессии нет; текст уйдёт в HARNESS_START_FAILED
                state.Init.TrySetException(new HarnessStartException("Codex не создал нить: " + text, null, null));
                return;
            }

            state.Events.Next((seq, at) => new ErrorEvent(state.Events.SessionId, seq, at, "codex", text, true));
            return;
        }

        if (isThread)
        {
            await CodexTurnMapper.ThreadReady(ctx, json.Get("result").GetValueOrDefault());
        }
    }

    private static void MapMalformed(CodexMapping ctx, HarnessMessage message)
    {
        const string code = "malformed_output";
        ctx.State.Events.Next((seq, at) => new ErrorEvent(
            ctx.State.Events.SessionId, seq, at, code, "строка stdout не JSON: " + message.Error, true, TextLimits.Tail(message.Line, 200)));
    }
}
