using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude;

/// <summary>
/// Control-протокол (docs/protocol.md, раздел 5 и 8): запрос прав <c>can_use_tool</c> → событие <c>approval</c>
/// (pending), ответ человеку — через RespondApproval; ответ CLI на наш interrupt закрывает ожидающие апрувы
/// (reason: interrupted); чужой control-запрос получает ошибку, чтобы харнес не ждал вечно.
/// </summary>
internal static class ClaudeControlMapper
{
    public static async Task MapControlRequestAsync(ClaudeMapping ctx, JsonElement message)
    {
        ctx.State.ResetStreaming();
        if (message.String("request_id") is not { } requestId || message.Get("request") is not { ValueKind: JsonValueKind.Object } request)
        {
            return;
        }

        switch (request.String("subtype"))
        {
            case ClaudeProtocol.CanUseTool:
                MapCanUseTool(ctx, requestId, request);
                break;
            case ClaudeProtocol.Interrupt:
                await ctx.SendAsync(ClaudeFrames.ControlAck(requestId));
                CloseApprovals(ctx.State, ApprovalReason.Interrupted);
                break;
            default:
                await ctx.SendAsync(ClaudeFrames.ControlError(requestId, "rharness: control-запрос не поддерживается: " + request.String("subtype")));
                break;
        }
    }

    public static void MapControlResponse(ClaudeMapping ctx, JsonElement message)
    {
        ctx.State.ResetStreaming();
        var response = message.Get("response").GetValueOrDefault();
        var ours = response.String("request_id") is { } id && id.StartsWith(ClaudeProtocol.RequestIdPrefix, StringComparison.Ordinal);
        if (ours && response.String("subtype") == ClaudeProtocol.Success)
        {
            // наш interrupt принят — прав, которые ждали ответа, харнес больше не спросит
            CloseApprovals(ctx.State, ApprovalReason.Interrupted);
        }
        else if (ours)
        {
            ctx.State.Events.Next((seq, at) => new ErrorEvent(
                ctx.State.Events.SessionId, seq, at, "interrupt", "interrupt отклонён: " + response.String("error"), true));
        }
    }

    /// <summary>Решение человека: событие resolved ставится до отправки ответа харнесу.</summary>
    public static void EmitResolved(ClaudeSessionState state, string approvalId, PendingApproval approval, ApprovalDecision decision) =>
        state.Events.Next((seq, at) => new ApprovalEvent(
            state.Events.SessionId, seq, at, approvalId, approval.Tool, approval.Input, approval.Description,
            ApprovalStatus.Resolved, decision));

    /// <summary>Закрывает всё ожидающее без решения человека (interrupt, конец хода).</summary>
    public static void CloseApprovals(ClaudeSessionState state, ApprovalReason reason)
    {
        foreach (var (id, approval) in state.ClosePendingApprovals())
        {
            state.Events.Next((seq, at) => new ApprovalEvent(
                state.Events.SessionId, seq, at, id, approval.Tool, approval.Input, approval.Description,
                ApprovalStatus.Resolved, null, reason));
        }
    }

    private static void MapCanUseTool(ClaudeMapping ctx, string requestId, JsonElement request)
    {
        var tool = request.String("tool_name") ?? "unknown";
        var input = request.Get("input") is { ValueKind: JsonValueKind.Object } o ? o : ClaudeAssistantMapper.EmptyInput;
        var description = Describe(tool, input) ?? request.String("description") ?? tool;
        // аргументы переживут освобождение JsonDocument строки: pending, resolved и control_response берут одну копию
        var detached = input.Clone();
        ctx.State.ApprovalPending(requestId, new PendingApproval(tool, detached, description));
        ctx.State.Events.Next((seq, at) => new ApprovalEvent(
            ctx.State.Events.SessionId, seq, at, requestId, tool, detached, description, ApprovalStatus.Pending));
    }

    /// <summary>Человекочитаемая строка для карточки апрува — её собирает адаптер (раздел 5).</summary>
    private static string? Describe(string tool, JsonElement input) => tool switch
    {
        ClaudeProtocol.Bash when input.String("command") is { } command => "Запустить команду: " + command,
        ClaudeProtocol.Edit or ClaudeProtocol.MultiEdit when input.String("file_path") is { } edited => "Изменить файл: " + edited,
        ClaudeProtocol.Write when input.String("file_path") is { } written => "Записать файл: " + written,
        "Read" when input.String("file_path") is { } read => "Прочитать файл: " + read,
        _ => null,
    };
}
