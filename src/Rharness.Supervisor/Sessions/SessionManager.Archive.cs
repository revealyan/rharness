using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Архив сессии (features 2.12, 4.40; R0.3): <c>session/archive</c> прячет закрытую или умершую строку из
/// <c>session/list</c> (история остаётся, <c>session/history</c> читается) и возвращает её обратно. Живую сессию
/// в архив не берём — сначала закрыть: иначе строка исчезла бы из списка, а события продолжали бы идти.
/// </summary>
public sealed partial class SessionManager
{
    public Task<EmptyResult> ArchiveAsync(SessionArchiveParams parms, CancellationToken ct) => Guard(() =>
    {
        FindKnown(parms.SessionId);
        if (parms.Archived && FindLive(parms.SessionId) is { } live && !live.IsExited)
        {
            throw new RpcException(HostErrors.InvalidParams("sessionId", "live"));
        }

        store.SetArchived(parms.SessionId, parms.Archived ? DateTime.UtcNow : null);
        return Task.FromResult(new EmptyResult());
    });
}
