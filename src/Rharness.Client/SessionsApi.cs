using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Методы <c>session/*</c> (раздел 3): сессия живёт, пока идёт канал; события каждой — <see cref="SupervisorClient.SessionEventReceived"/>
/// (фильтр по sessionId — <see cref="SupervisorClient.SubscribeSessionEvents"/>). Ответ <c>{}</c> возвращается как Task.
/// История и имя (R0.5) читают и меняют наше хранилище — работают и для закрытых сессий.
/// </summary>
public sealed partial class SessionsApi(RpcConnection connection)
{
    /// <summary>Спека запуска = ряд чипов композера; с <c>ResumeSessionId</c> — продолжение (промпт обязателен). Отвечается после init-сообщения харнеса.</summary>
    public Task<SessionStartResult> StartAsync(SessionStartParams spec, CancellationToken ct = default) =>
        connection.CallAsync<SessionStartResult>(Methods.SessionStart, spec.ToJson(), ct);

    /// <summary>Один вызов — один ход; конец хода виден событием <c>turnEnd</c>. Ход идёт — реплика встанет в очередь супервизора
    /// (уйдёт харнесу после <c>turnEnd</c>; Esc вернёт её уведомлением <see cref="SupervisorClient.UserMessageReturned"/>, R0.4).
    /// <paramref name="attachments"/> — файлы и картинки base64 (до 10 МБ файл, 25 МБ суммарно; сверх → -32602 <c>tooLarge</c>,
    /// харнес не примет → <c>unsupportedAttachment</c>). Ошибки: SESSION_NOT_FOUND, PROCESS_DIED.</summary>
    public Task SendMessageAsync(string sessionId, string text, IReadOnlyList<Attachment>? attachments = null, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.SessionSendMessage, new SessionSendMessageParams(sessionId, text, attachments as Attachment[] ?? attachments?.ToArray()).ToJson(), ct);

    /// <summary>Эффект — <c>turnEnd</c> со <c>stopReason: "interrupted"</c>; без cap <c>interrupt</c> — NOT_SUPPORTED.</summary>
    public Task InterruptAsync(string sessionId, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.SessionInterrupt, new SessionInterruptParams(sessionId).ToJson(), ct);

    /// <summary>Живые и закрытые (из хранилища, <c>state: exited</c>) сессии — новые сверху; <paramref name="includeArchived"/> —
    /// вместе с архивными (<c>archived: true</c>, R0.3) — их список отдаёт только по явному запросу.</summary>
    public Task<SessionListResult> ListAsync(bool includeArchived = false, CancellationToken ct = default) =>
        connection.CallAsync<SessionListResult>(Methods.SessionList, new SessionListParams(includeArchived).ToJson(), ct);

    /// <summary>Kill-tree; события <c>processState</c> и <c>sessionEnd</c> уходят до ответа. Строка в списке остаётся закрытой.</summary>
    public Task CloseAsync(string sessionId, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.SessionClose, new SessionCloseParams(sessionId).ToJson(), ct);

    /// <summary>Одна страница истории (до 500 событий после <paramref name="afterSeq"/>); <c>NextAfterSeq</c> — есть ли ещё.</summary>
    public Task<SessionHistoryResult> HistoryAsync(string sessionId, long? afterSeq = null, CancellationToken ct = default) =>
        connection.CallAsync<SessionHistoryResult>(Methods.SessionHistory, new SessionHistoryParams(sessionId, afterSeq).ToJson(), ct);

    /// <summary>Вся история сессии по страницам, по порядку <c>seq</c> — для построения транскрипта при открытии.</summary>
    public async Task<List<SessionEvent>> HistoryAllAsync(string sessionId, CancellationToken ct = default)
    {
        List<SessionEvent> events = [];
        long? after = null;
        do
        {
            var page = await HistoryAsync(sessionId, after, ct).ConfigureAwait(false);
            events.AddRange(page.Events);
            after = page.NextAfterSeq;
        }
        while (after is not null);

        return events;
    }

    /// <summary>Ручное имя сессии (<c>session/rename</c>): сохраняется у супервизора, переживает перезапуск.</summary>
    public Task RenameAsync(string sessionId, string title, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.SessionRename, new SessionRenameParams(sessionId, title).ToJson(), ct);

    /// <summary>
    /// Перенос сессии (features 7.3, R0.5c): новая сессия в том же проекте с чистым контекстом и саммари этой вместо истории
    /// (<c>parentId</c> = старая, имя «→ старое»); живой саммари делает сам харнес одним ходом (до 2 мин), закрытой — фоновый
    /// микрозапрос по истории из базы. Живая старая закрывается — её <c>processState</c>/<c>sessionEnd</c> уходят до ответа.
    /// Ошибки: SESSION_NOT_FOUND, SESSION_BUSY (ход идёт — сначала interrupt), NOT_SUPPORTED (<c>targetHarness</c> иной → <c>{feature: "handoff:&lt;harness&gt;"}</c>).
    /// </summary>
    public Task<SessionStartResult> HandoffAsync(string sessionId, string? targetHarness = null, CancellationToken ct = default) =>
        connection.CallAsync<SessionStartResult>(Methods.SessionHandoff, new SessionHandoffParams(sessionId, targetHarness).ToJson(), ct);

    /// <summary>Меню команд сессии (R0.6): по capabilities харнеса — тот же список, что <c>commands</c> в <c>session/start</c>.</summary>
    public Task<SessionCommandsResult> CommandsAsync(string sessionId, CancellationToken ct = default) =>
        connection.CallAsync<SessionCommandsResult>(Methods.SessionCommands, new SessionCommandsParams(sessionId).ToJson(), ct);

    /// <summary>
    /// Команда из меню: <c>method</c>-команды (<c>interrupt</c>) выполняет супервизор, <c>rename</c>/<c>resume</c> — только через свои методы
    /// (NOT_SUPPORTED), <c>slash</c>-команды (<c>compact</c>, <c>cost</c>, <c>model</c>) уходят харнесу сообщением — один ход, ответ событиями.
    /// </summary>
    public Task CommandAsync(string sessionId, string command, string? args = null, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.SessionCommand, new SessionCommandParams(sessionId, command, args).ToJson(), ct);
    /// <summary>В архив (<c>archived: true</c> — скрыта из списка, история читается) или из архива; живую не берёт (-32602 <c>reason: live</c>).</summary>
    public Task ArchiveAsync(string sessionId, bool archived, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.SessionArchive, new SessionArchiveParams(sessionId, archived).ToJson(), ct);
}
