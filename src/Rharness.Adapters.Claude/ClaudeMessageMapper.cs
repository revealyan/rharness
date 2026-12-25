using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude;

/// <summary>
/// Диспетчер: разобранная строка stdout Claude Code → маппер по полю <c>type</c>. Битая строка → событие
/// <c>error</c> без падения потока; неизвестный <c>type</c> (новая версия харнеса) — молча пропускается.
/// </summary>
internal static class ClaudeMessageMapper
{
    public static async Task MapAsync(ClaudeMapping ctx, HarnessMessage message)
    {
        if (!message.IsJson)
        {
            MapMalformed(ctx, message);
            return;
        }

        switch (message.Json.String("type"))
        {
            case ClaudeProtocol.Assistant:
                ClaudeAssistantMapper.MapAssistant(ctx, message.Json);
                break;
            case ClaudeProtocol.StreamEvent:
                ClaudeAssistantMapper.MapStreamEvent(ctx, message.Json);
                break;
            case ClaudeProtocol.User:
                ClaudeToolResultMapper.MapUser(ctx, message.Json);
                break;
            case ClaudeProtocol.System:
                await ClaudeResultMapper.MapSystemAsync(ctx, message.Json);
                break;
            case ClaudeProtocol.Result:
                ClaudeResultMapper.MapResult(ctx, message.Json);
                break;
            case ClaudeProtocol.ControlRequest:
                await ClaudeControlMapper.MapControlRequestAsync(ctx, message.Json);
                break;
            case ClaudeProtocol.ControlResponse:
                ClaudeControlMapper.MapControlResponse(ctx, message.Json);
                break;
        }
    }

    private static void MapMalformed(ClaudeMapping ctx, HarnessMessage message)
    {
        const string code = "malformed_output";
        ctx.State.Events.Next((seq, at) => new ErrorEvent(
            ctx.State.Events.SessionId, seq, at, code, "строка stdout не JSON: " + message.Error, true, TextLimits.Tail(message.Line, 200)));
    }
}
