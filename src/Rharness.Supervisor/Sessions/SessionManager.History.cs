using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// История и имя (R0.5, раздел 3 протокола): <c>session/history</c> — события из хранилища страницами по 500 в том же
/// виде, что шли уведомлениями; <c>session/rename</c> — имя в хранилище и в живой сессии, если она в памяти.
/// Оба метода работают и для закрытых сессий (известны хранилищу, пережили перезапуск).
/// </summary>
public sealed partial class SessionManager
{
    /// <summary>Страница <c>session/history</c> (раздел 3).</summary>
    public const int HistoryPageSize = 500;

    public Task<SessionHistoryResult> HistoryAsync(SessionHistoryParams parms, CancellationToken ct)
    {
        FindKnown(parms.SessionId);
        var afterSeq = parms.AfterSeq ?? 0;
        if (afterSeq < 0)
        {
            throw new RpcException(HostErrors.InvalidParams("afterSeq", "negative"));
        }

        // на одну больше страницы: есть ли следующая — видно по лишней строке, без отдельного COUNT
        var rows = store.Events(parms.SessionId, afterSeq, HistoryPageSize + 1);
        var page = rows.Take(HistoryPageSize).Select(r => (SessionEvent)JsonSerializer.Deserialize(r.Json, ProtocolJson.Wire.SessionEvent)!).ToArray();
        return Task.FromResult(new SessionHistoryResult(page, rows.Count > HistoryPageSize ? page[^1].Seq : null));
    }

    public Task<EmptyResult> RenameAsync(SessionRenameParams parms, CancellationToken ct)
    {
        var live = FindKnown(parms.SessionId);
        var title = SessionTitles.Manual(SessionErrors.Require(parms.Title, "title"));
        if (live is not null)
        {
            live.Title = title;
        }

        store.SetTitle(parms.SessionId, title);
        return Task.FromResult(new EmptyResult());
    }
}
