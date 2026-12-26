using System.Text.Json.Serialization;

namespace Rharness.Protocol;

/// <summary>
/// Реплика человека (R0.3b): супервизор ставит её в транскрипт при <c>session/start</c> с промптом и при
/// <c>session/sendMessage</c> — в базу и в канал с общим порядком <c>seq</c> (насос размещает её перед первым
/// событием хода, который она вызвала). В историю прошлой сессии попадает через <c>session/history</c>; при импорте
/// чужой сессии — из родного jsonl. Оболочка своё сообщение рисует сама в момент отправки, живое <c>userMessage</c>
/// не дублирует — зато при открытии прошлой сессии реплики человека на месте.
/// R0.4: реплика, поставленная в очередь (ход уже шёл), попадает сюда только когда реально ушла харнесу; не ушла —
/// <see cref="UserMessageReturnedNotification"/>.
/// </summary>
/// <param name="Attachments">R0.4: сведения о вложениях (имя, mime, размер) — данные в транскрипте не хранятся.</param>
public sealed record UserMessageEvent(
    string SessionId,
    long Seq,
    DateTime At,
    string Text,
    AttachmentInfo[]? Attachments = null) : SessionEvent(SessionId, Seq, At)
{
    /// <inheritdoc />
    [JsonIgnore]
    public override string Kind => Kinds.UserMessage;
}

/// <summary>
/// Уведомление <c>session/userMessageReturned</c> (R0.4, features 1.18 — ответ владельца 6): реплика стояла в очереди
/// супервизора (ход уже шёл, харнес её ещё не получил), человек нажал Esc — <c>session/interrupt</c> вернул её, в харнес
/// она не ушла и в транскрипт не попала. Оболочка возвращает текст и чипы вложений в инпут. Одно уведомление на реплику,
/// по порядку постановки; одно и то же сообщение с <c>text</c> и <c>attachments</c>, что отправлялось. Не событие
/// <c>session/event</c>: вне транскрипта, без <c>seq</c>, в историю не пишется.
/// </summary>
public sealed record UserMessageReturnedNotification(string SessionId, string Text, AttachmentInfo[]? Attachments = null);
