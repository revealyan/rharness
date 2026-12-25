using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>Общие помощники тестов клиента: кадры-ответы от имени супервизора, разбор кадров, «барьер» (запрос-ответ после уведомлений).</summary>
internal static class ClientTest
{
    /// <summary>Потолок ожидания в тестах: всё локальное, дольше — зависание.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>Токен отмены xunit v3 — на случай зависшего ожидания.</summary>
    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static RpcMessage Decode(string frame) => RpcFraming.Decode(frame)!;

    /// <summary>Кадр-ответ с результатом.</summary>
    public static string Ok(long id, string resultJson) => $$"""{"jsonrpc":"2.0","id":{{id}},"result":{{resultJson}}}""";

    /// <summary>Кадр-ответ с ошибкой (раздел 6).</summary>
    public static string Fail(long id, int code, string message, string? dataJson = null)
    {
        var data = dataJson is null ? "" : $",\"data\":{dataJson}";
        return $$$"""{"jsonrpc":"2.0","id":{{{id}}},"error":{"code":{{{code}}},"message":"{{{message}}}"{{{data}}}}}""";
    }

    /// <summary>Кадр-уведомление от супервизора.</summary>
    public static string Notify(string method, string paramsJson) =>
        $$"""{"jsonrpc":"2.0","method":"{{method}}","params":{{paramsJson}}}""";

    public static JsonElement Element(string json) => JsonDocument.Parse(json).RootElement.Clone();

    public static T Result<T>(RpcMessage response, JsonTypeInfo<T> typeInfo) =>
        JsonSerializer.Deserialize(response.Result!.Value, typeInfo)!;

    public static JsonElement Params(RpcMessage request) => request.Params ?? RpcMessage.EmptyObject;

    /// <summary>JSON без учёта порядка свойств и пробелов.</summary>
    public static bool SameJson(JsonElement a, JsonElement b) => JsonElement.DeepEquals(a, b);

    /// <summary>Ждёт, пока цикл чтения обработает всё отправленное раньше: запрос-ответ после уведомлений (голый транспорт).</summary>
    public static async Task BarrierAsync(RpcConnection connection, InMemoryTransport transport)
    {
        var pending = connection.RequestAsync("ping", RpcMessage.EmptyObject, Ct);
        var id = Decode(await transport.ReceiveAsync(Ct)).Id!.Value;
        transport.Send(Ok(id, "{}"));
        await pending.WaitAsync(Timeout, Ct);
    }

    /// <summary>То же поверх <see cref="FakeSupervisor"/>: он читает транспорт сам, поэтому ответ на «ping» даёт он.</summary>
    public static Task BarrierAsync(SupervisorClient client) =>
        client.Connection.RequestAsync("ping", RpcMessage.EmptyObject, Ct).WaitAsync(Timeout, Ct);
}
