using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Ответ на запрос прав (раздел 5): решение идёт отдельным методом <c>approval/respond</c>, а не результатом
/// <c>approval/request</c> — чтобы супервизор мог ответить ошибкой: APPROVAL_EXPIRED («просрочено → отказано»), APPROVAL_NOT_FOUND.
/// </summary>
public sealed class ApprovalApi(RpcConnection connection)
{
    /// <param name="decision"><see cref="ApprovalDecision"/>; в сборке 1 <c>allowAlways</c> действует как <c>allowForSession</c>.</param>
    public Task RespondAsync(string approvalId, ApprovalDecision decision, CancellationToken ct = default) =>
        connection.RespondApprovalAsync(approvalId, decision, ct);
}
