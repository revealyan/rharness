using System.Text.Json.Serialization;

namespace Rharness.Protocol;

/// <summary>
/// Конверт события <c>session/event</c>: <c>{sessionId, seq, at, kind}</c>, полезная нагрузка — плоско в том же объекте
/// (docs/protocol.md, раздел 4). Сериализуется как union: дискриминатор <c>kind</c> выбирает наследника
/// (атрибуты <see cref="JsonDerivedTypeAttribute"/> стоят на наследниках), source-gen подставляет тип при чтении.
/// </summary>
/// <param name="SessionId">Сессия, к которой относится событие.</param>
/// <param name="Seq">Номер по возрастанию без пропусков в пределах сессии; пропуск = потеря транспортом.</param>
/// <param name="At">Момент события, ISO-8601 UTC.</param>
/// <remarks>
/// ? решение дочки: <see cref="Kind"/> — вычисляемое свойство, а не поле конструктора: значение дискриминатора
/// и так определяется типом наследника, хранить его отдельно — возможность рассинхронизировать.
/// </remarks>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
public abstract record SessionEvent(string SessionId, long Seq, DateTime At)
{
    /// <summary>Вид события — значение <c>kind</c> (из <see cref="Kinds"/>); на проводе его пишет дискриминатор union.</summary>
    [JsonIgnore]
    public abstract string Kind { get; }
}
