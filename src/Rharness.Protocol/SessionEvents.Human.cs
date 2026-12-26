using System.Text.Json.Serialization;

namespace Rharness.Protocol;

/// <summary>
/// Реплика человека (R0.3b): супервизор ставит её в транскрипт при <c>session/start</c> с промптом и при
/// <c>session/sendMessage</c> — в базу и в канал с общим порядком <c>seq</c> (насос размещает её перед первым
/// событием хода, который она вызвала). В историю прошлой сессии попадает через <c>session/history</c>; при импорте
/// чужой сессии — из родного jsonl. Оболочка своё сообщение рисует сама в момент отправки, живое <c>userMessage</c>
/// не дублирует — зато при открытии прошлой сессии реплики человека на месте.
/// </summary>
public sealed record UserMessageEvent(string SessionId, long Seq, DateTime At, string Text) : SessionEvent(SessionId, Seq, At)
{
    /// <inheritdoc />
    [JsonIgnore]
    public override string Kind => Kinds.UserMessage;
}
