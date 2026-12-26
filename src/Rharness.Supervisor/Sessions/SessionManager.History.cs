using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// История и имя (R0.5, раздел 3 протокола): <c>session/history</c> — события из хранилища страницами по 500 в том же
/// виде, что шли уведомлениями; <c>session/rename</c> — имя в хранилище и в живой сессии, если она в памяти.
/// Оба метода работают и для закрытых сессий (известны хранилищу, пережили перезапуск). Работа синхронная, но ошибка
/// уходит в задачу — как у остальных методов.
/// </summary>
public sealed partial class SessionManager
{
    /// <summary>Страница <c>session/history</c> (раздел 3).</summary>
    public const int HistoryPageSize = 500;

    public Task<SessionHistoryResult> HistoryAsync(SessionHistoryParams parms, CancellationToken ct) =>
        Guard(() => Task.FromResult(History(parms)));

    /// <summary>
    /// Ручное имя: с этого момента автоматическое (микрозапрос R0.5c) его не перезаписывает — флаг в памяти и в базе (схема 15).
    /// Уведомление <c>session/renamed</c> с <c>source: manual</c> получают все клиенты, включая того, кто звал метод.
    /// </summary>
    public async Task<EmptyResult> RenameAsync(SessionRenameParams parms, CancellationToken ct)
    {
        var live = FindKnown(parms.SessionId);
        var title = SessionTitles.Manual(SessionErrors.Require(parms.Title, "title"));
        if (live is not null)
        {
            live.Title = title;
            live.MarkTitleManual();
        }

        store.SetTitle(parms.SessionId, title, manual: true);
        await outbound.NotifySessionRenamedAsync(new SessionRenamedNotification(parms.SessionId, title, SessionTitleSource.Manual), ct).ConfigureAwait(false);
        return new EmptyResult();
    }

    private SessionHistoryResult History(SessionHistoryParams parms)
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
        return new SessionHistoryResult(page, rows.Count > HistoryPageSize ? page[^1].Seq : null);
    }

    private static Task<T> Guard<T>(Func<Task<T>> work)
    {
        try
        {
            return work();
        }
        catch (RpcException e)
        {
            return Task.FromException<T>(e);
        }
    }
}
