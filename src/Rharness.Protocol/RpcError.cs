using System.Text.Json;
using System.Text.Json.Nodes;

namespace Rharness.Protocol;

/// <summary>
/// Объект <c>error</c> ответа JSON-RPC 2.0 (docs/protocol.md, раздел 6).
/// <c>code</c> — число (требование JSON-RPC), <c>message</c> — короткая английская строка для логов
/// (оболочка свой текст берёт по коду), <c>data</c> — объект с деталями или отсутствует.
/// </summary>
/// <param name="Code">Число; известные значения — <see cref="RpcErrorCode"/>.</param>
/// <param name="Message">Английская строка для логов.</param>
/// <param name="Data">Детали — JSON-объект; null — поле не пишется.</param>
public sealed record RpcError(int Code, string Message, JsonElement? Data = null)
{
    /// <summary>-32700: строка не JSON.</summary>
    public static RpcError ParseError() => new((int)RpcErrorCode.ParseError, "Parse error");

    /// <summary>-32600: не объект (batch), нет <c>jsonrpc</c>.</summary>
    public static RpcError InvalidRequest() => new((int)RpcErrorCode.InvalidRequest, "Invalid Request");

    /// <summary>-32601: неизвестный метод; <c>data: {"method"}</c> — имя, которое пришло.</summary>
    public static RpcError MethodNotFound(string? method) => new(
        (int)RpcErrorCode.MethodNotFound,
        "Method not found",
        method is null ? null : JsonSerializer.SerializeToElement(new JsonObject { ["method"] = method }, ProtocolJson.Default.JsonObject));
}
