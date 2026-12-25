using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Типизированные вызовы над <see cref="RpcConnection"/> для ресурсных классов (<see cref="AccountsApi"/> и соседей):
/// params → JSON через <see cref="ProtocolJson"/> (тип выводится по аргументу), result → DTO. Ошибки канала — те же,
/// что у <see cref="RpcConnection.RequestAsync"/>.
/// </summary>
internal static class RpcCalls
{
    /// <summary>DTO → JSON-элемент единственным контекстом канала.</summary>
    public static JsonElement ToJson<T>(this T value) => JsonSerializer.SerializeToElement(value, TypeInfo<T>());

    /// <summary>Тип должен быть зарегистрирован в <see cref="ProtocolJson"/> — иначе это ошибка сборки Protocol, а не клиента.</summary>
    public static JsonTypeInfo<T> TypeInfo<T>() =>
        ProtocolJson.Wire.GetTypeInfo(typeof(T)) as JsonTypeInfo<T>
        ?? throw new InvalidOperationException($"Тип {typeof(T).Name} не зарегистрирован в ProtocolJson.");

    /// <summary>Запрос с пустыми параметрами (<c>{}</c>).</summary>
    public static Task<TResult> CallAsync<TResult>(this RpcConnection connection, string method, CancellationToken ct, TimeSpan? timeout = null) =>
        connection.CallAsync<TResult>(method, RpcMessage.EmptyObject, ct, timeout);

    /// <summary>Запрос и чтение <c>result</c> в <typeparamref name="TResult"/>.</summary>
    public static async Task<TResult> CallAsync<TResult>(this RpcConnection connection, string method, JsonElement parms, CancellationToken ct, TimeSpan? timeout = null)
    {
        var result = await connection.RequestAsync(method, parms, ct, timeout).ConfigureAwait(false);
        return result is { } value
            ? JsonSerializer.Deserialize(value, TypeInfo<TResult>())!
            : throw new InvalidOperationException($"Ответ на '{method}' пришёл без result.");
    }
}
