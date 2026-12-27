using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Codex;

/// <summary>
/// Запросы прав от app-server (docs/protocol.md, раздел 5 и 8): <c>item/commandExecution/requestApproval</c> и
/// <c>item/fileChange/requestApproval</c> — входящие JSON-RPC-запросы → событие <c>approval</c> (pending); ответ человека
/// — <see cref="CodexFrames.ApprovalResponse"/> с тем же id (allow* → accept / acceptForSession, deny → decline).
/// <c>serverRequest/resolved</c> и конец хода закрывают ожидающее; прочие запросы (tool/requestUserInput — эксперимент)
/// получают ошибку, чтобы харнес не ждал вечно.
/// </summary>
internal static class CodexApprovals
{
    private const string Shell = "shell";
    private const string ApplyPatch = "apply_patch";

    public static async Task HandleRequestAsync(CodexMapping ctx, JsonElement request)
    {
        var id = request.Get("id").GetValueOrDefault();
        switch (request.String("method"))
        {
            case CodexProtocol.CommandRequestApproval:
                MapRequest(ctx, id, request.Get("params").GetValueOrDefault(), Shell);
                break;
            case CodexProtocol.FileChangeRequestApproval:
                MapFileChange(ctx, id, request.Get("params").GetValueOrDefault());
                break;
            default:
                await ctx.SendAsync(CodexFrames.ErrorResponse(id, "rharness: запрос не поддерживается: " + request.String("method")));
                break;
        }
    }

    /// <summary>Харнес сам снял запрос (ход прерван/завершён) — закрываем ожидающее без решения.</summary>
    public static void ServerResolved(CodexMapping ctx, JsonElement json)
    {
        var key = Key(json.Get("params").GetValueOrDefault().Get("requestId").GetValueOrDefault());
        if (key.Length == 0 || ctx.State.ApprovalResolved(key) is not { } approval)
        {
            return;
        }

        ctx.State.Events.Next((seq, at) => new ApprovalEvent(
            ctx.State.Events.SessionId, seq, at, key, approval.Tool, approval.Input, approval.Description,
            ApprovalStatus.Resolved, null, ApprovalReason.Policy));
    }

    /// <summary>Решение человека: событие resolved ставится до отправки ответа харнесу.</summary>
    public static void EmitResolved(CodexSessionState state, PendingApproval approval, ApprovalDecision decision) =>
        state.Events.Next((seq, at) => new ApprovalEvent(
            state.Events.SessionId, seq, at, Key(approval.Id), approval.Tool, approval.Input, approval.Description,
            ApprovalStatus.Resolved, decision));

    /// <summary>Закрывает всё ожидающее без решения человека (interrupt, конец хода, смерть процесса).</summary>
    public static void CloseApprovals(CodexSessionState state, ApprovalReason reason)
    {
        foreach (var approval in state.ClosePendingApprovals())
        {
            state.Events.Next((seq, at) => new ApprovalEvent(
                state.Events.SessionId, seq, at, Key(approval.Id), approval.Tool, approval.Input, approval.Description,
                ApprovalStatus.Resolved, null, reason));
        }
    }

    /// <summary>approvalId нашего канала — id запроса как на проводе (число текстом, строка — как есть).</summary>
    internal static string Key(JsonElement id) => id.ValueKind switch
    {
        JsonValueKind.String => id.GetString() ?? string.Empty,
        JsonValueKind.Number => id.GetRawText(),
        _ => string.Empty,
    };

    private static void MapRequest(CodexMapping ctx, JsonElement id, JsonElement parameters, string tool)
    {
        var command = parameters.String("command");
        var input = command is null
            ? CodexItemMapper.EmptyInput
            : CodexJson.Input(("command", parameters.Get("command")), ("cwd", parameters.Get("cwd")));
        var description = command is null ? "Запустить команду (Codex не передал текст)" : "Запустить команду: " + command;
        Pending(ctx, id, tool, input, description);
    }

    /// <summary>Правки: аргументы запроса — только itemId; состав правок берём из начатого элемента fileChange.</summary>
    private static void MapFileChange(CodexMapping ctx, JsonElement id, JsonElement parameters)
    {
        var item = ctx.State.ItemPayload(parameters.String("itemId") ?? string.Empty);
        var paths = item.Items("changes").Select(c => c.String("path")).Where(p => p is not null).Select(p => p!).ToList();
        var input = paths.Count == 0
            ? CodexItemMapper.EmptyInput
            : CodexJson.Input(("changes", CodexJson.StringArray(paths.ToArray())));
        Pending(ctx, id, ApplyPatch, input, paths.Count == 0 ? "Изменить файлы" : "Изменить файлы: " + string.Join(", ", paths));
    }

    private static void Pending(CodexMapping ctx, JsonElement id, string tool, JsonElement input, string description)
    {
        var key = Key(id);
        var detached = input.Clone();
        ctx.State.ApprovalPending(key, new PendingApproval(id.Clone(), tool, detached, description));
        ctx.State.Events.Next((seq, at) => new ApprovalEvent(
            ctx.State.Events.SessionId, seq, at, key, tool, detached, description, ApprovalStatus.Pending));
    }
}
