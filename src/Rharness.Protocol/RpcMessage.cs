using System.Text.Json;

namespace Rharness.Protocol;

/// <summary>
/// Один объект канала JSON-RPC 2.0 — все четыре вида в одном record (docs/protocol.md, раздел 1):
/// запрос (<see cref="Id"/> + <see cref="Method"/> + <see cref="Params"/>), уведомление (<see cref="Method"/>, без id),
/// результат (<see cref="Id"/> + <see cref="Result"/>), ошибка (<see cref="Id"/> + <see cref="Error"/>).
/// <see cref="Params"/> и <see cref="Result"/> — сырые JSON-значения: получатель читает их в свой DTO через <see cref="ProtocolJson"/>.
/// </summary>
/// <remarks>
/// ? решение дочки: <c>id</c> пишется только когда задан. Отсюда ответ-ошибка с неизвестным id (-32700/-32600)
/// уходит без <c>"id":null</c> (раздел 6 просит с ним): source-gen с одним свойством <c>long?</c> не умеет писать
/// null для ошибок и пропускать его для уведомлений — это был бы ручной конвертер. Получатель не различает
/// «id нет» и «id: null» (оба — не с чем коррелировать), так что для наших сторон поведение то же.
/// </remarks>
/// <param name="Jsonrpc">Всегда "2.0" на проводе; null — если поле отсутствовало во входящем объекте (это -32600, проверяет диспетчер).</param>
/// <param name="Id">Целое число; null — уведомление или ответ с неизвестным id.</param>
/// <param name="Method">Имя метода; null — в ответах.</param>
/// <param name="Params">Аргументы запроса или уведомления (объект).</param>
/// <param name="Result">Результат ответа; для подтверждения <c>approval/request</c> — JSON null (<see cref="NullValue"/>).
/// Входящий <c>result: null</c> читается как null — не отличается от отсутствующего поля.</param>
/// <param name="Error">Ошибка ответа.</param>
public sealed record RpcMessage(
    string? Jsonrpc = null,
    long? Id = null,
    string? Method = null,
    JsonElement? Params = null,
    JsonElement? Result = null,
    RpcError? Error = null)
{
    /// <summary>Значение поля <c>jsonrpc</c>.</summary>
    public const string Version = "2.0";

    /// <summary>Пустой объект <c>{}</c> — для <c>params</c> и <c>result</c> методов, которым нечего передавать.</summary>
    public static JsonElement EmptyObject { get; } = JsonSerializer.SerializeToElement(new EmptyResult(), ProtocolJson.Default.EmptyResult);

    /// <summary>JSON <c>null</c> — результат-подтверждение «карточка показана» на запрос <c>approval/request</c> (раздел 5).</summary>
    public static JsonElement NullValue { get; } = JsonDocument.Parse("null").RootElement.Clone();

    /// <summary>Запрос: <c>id</c> + <c>method</c> + <c>params</c>.</summary>
    public static RpcMessage Request(long id, string method, JsonElement? parms = null) => new(Version, id, method, Params: parms);

    /// <summary>Уведомление: <c>method</c> + <c>params</c>, без <c>id</c>.</summary>
    public static RpcMessage Notification(string method, JsonElement? parms = null) => new(Version, null, method, Params: parms);

    /// <summary>Ответ с результатом.</summary>
    public static RpcMessage Success(long id, JsonElement? result) => new(Version, id, null, Result: result);

    /// <summary>Ответ с ошибкой; <paramref name="id"/> null — когда id запроса неизвестен (разбор не удался).</summary>
    public static RpcMessage Failure(long? id, RpcError error) => new(Version, id, null, Error: error);
}
