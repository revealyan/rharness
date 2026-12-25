using System.Text.Json;
using System.Text.Json.Nodes;
using Rharness.Protocol;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Ошибка протокола из обработчика: роутер превращает её в ответ <c>error</c> с тем же кодом и data (docs/protocol.md, раздел 6).
/// Обработчики бросают её вместо того, чтобы собирать конверт самим: <c>throw new RpcException(RpcErrorCode.HarnessNotInstalled, …)</c>.
/// </summary>
public sealed class RpcException : Exception
{
    /// <param name="error">Готовый объект ошибки — например, из фабрик <see cref="HostErrors"/>.</param>
    public RpcException(RpcError error) : base(error.Message) => Error = error;

    /// <param name="code">Код из раздела 6.</param>
    /// <param name="message">Короткая английская строка для логов.</param>
    /// <param name="data">Детали — JSON-объект или null.</param>
    public RpcException(RpcErrorCode code, string message, JsonElement? data = null) : this(new RpcError((int)code, message, data))
    {
    }

    /// <summary>Объект <c>error</c> для ответа.</summary>
    public RpcError Error { get; }
}

/// <summary>Фабрики ошибок, которые порождает сам хост (для них в Protocol фабрик нет — там только конвертные).</summary>
public static class HostErrors
{
    public static RpcError NotInitialized() => new((int)RpcErrorCode.NotInitialized, "Not initialized");

    public static RpcError InvalidParams(string? field, string reason) => new(
        (int)RpcErrorCode.InvalidParams,
        "Invalid params",
        Data(new JsonObject
        {
            ["field"] = field,
            ["reason"] = reason,
        }));

    public static RpcError InternalError(string? detail) => new(
        (int)RpcErrorCode.InternalServerError,
        "Internal error",
        detail is null ? null : Data(new JsonObject { ["detail"] = detail }));

    /// <summary>-32001, <c>data: {"supported":["1"]}</c> (раздел 2).</summary>
    public static RpcError ProtocolVersionMismatch() => new(
        (int)RpcErrorCode.ProtocolVersionMismatch,
        "Protocol version mismatch",
        Data(new JsonObject { ["supported"] = new JsonArray(ProtocolInfo.Version) }));

    /// <summary>-32014, <c>data: {"feature": …}</c> — заглушки методов и возможности за горизонтом сборки.</summary>
    public static RpcError NotSupported(string feature) => new(
        (int)RpcErrorCode.NotSupported,
        "Not supported",
        Data(new JsonObject { ["feature"] = feature }));

    /// <summary><c>data</c> ошибки из JSON-объекта — для кодов задач 5–8 (<c>{harness}</c>, <c>{accountId}</c>, …) через контекст канала.</summary>
    public static JsonElement Data(JsonObject obj) => JsonSerializer.SerializeToElement(obj, ProtocolJson.Wire.JsonObject);
}
