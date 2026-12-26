using System.Text.Json.Serialization;

namespace Rharness.Protocol;

/// <summary>
/// Конверт события <c>session/event</c>: <c>{sessionId, seq, at, kind}</c>, полезная нагрузка — плоско в том же объекте
/// (docs/protocol.md, раздел 4). Сериализуется как union: дискриминатор <c>kind</c> выбирает наследника
/// (по одному <see cref="JsonDerivedTypeAttribute"/> на наследника — все на базовом типе, так требует source-gen),
/// source-gen подставляет тип при чтении <see cref="SessionEvent"/>.
/// </summary>
/// <param name="SessionId">Сессия, к которой относится событие.</param>
/// <param name="Seq">Номер по возрастанию без пропусков в пределах сессии; пропуск = потеря транспортом.</param>
/// <param name="At">Момент события, ISO-8601 UTC.</param>
/// <remarks>
/// ? решение дочки: <see cref="Kind"/> — вычисляемое свойство, а не поле конструктора: значение дискриминатора
/// и так определяется типом наследника, хранить его отдельно — возможность рассинхронизировать.
/// ? решение дочки: на проводе <c>kind</c> идёт первым свойством объекта (<c>{"kind":"textDelta","sessionId":…}</c>),
/// а не четвёртым, как в примерах раздела 4: полиморфный читатель System.Text.Json требует дискриминатор
/// первым и иначе падает «must specify a type discriminator». Порядок свойств в JSON не семантичен, обе стороны
/// свои; чтобы читать примеры как есть, нужен ручной конвертер вместо union.
/// </remarks>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(UserMessageEvent), Kinds.UserMessage)]
[JsonDerivedType(typeof(TextDeltaEvent), Kinds.TextDelta)]
[JsonDerivedType(typeof(ThinkingDeltaEvent), Kinds.ThinkingDelta)]
[JsonDerivedType(typeof(ThinkingEndEvent), Kinds.ThinkingEnd)]
[JsonDerivedType(typeof(ToolStartEvent), Kinds.ToolStart)]
[JsonDerivedType(typeof(ToolEndEvent), Kinds.ToolEnd)]
[JsonDerivedType(typeof(FileEditEvent), Kinds.FileEdit)]
[JsonDerivedType(typeof(CommandEvent), Kinds.Command)]
[JsonDerivedType(typeof(ApprovalEvent), Kinds.Approval)]
[JsonDerivedType(typeof(UsageEvent), Kinds.Usage)]
[JsonDerivedType(typeof(ErrorEvent), Kinds.Error)]
[JsonDerivedType(typeof(TurnEndEvent), Kinds.TurnEnd)]
[JsonDerivedType(typeof(CompactBoundaryEvent), Kinds.CompactBoundary)]
[JsonDerivedType(typeof(ProcessStateEvent), Kinds.ProcessState)]
[JsonDerivedType(typeof(SessionEndEvent), Kinds.SessionEnd)]
public abstract record SessionEvent(string SessionId, long Seq, DateTime At)
{
    /// <summary>Вид события — значение <c>kind</c> (из <see cref="Kinds"/>); на проводе его пишет дискриминатор union.</summary>
    [JsonIgnore]
    public abstract string Kind { get; }
}
