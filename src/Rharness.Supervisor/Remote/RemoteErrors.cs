using System.Text.Json.Nodes;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Remote;

/// <summary>Ошибки Remote control (раздел 6): -32050 при handshake с неверным токеном; -32602 — порт занят, диапазоны.</summary>
public static class RemoteErrors
{
    /// <summary>-32050 REMOTE_UNAUTHORIZED: <c>data: {"reason": "badToken"}</c>; после ответа соединение закрывается.</summary>
    public static RpcError Unauthorized(string reason) => new(
        (int)RpcErrorCode.RemoteUnauthorized,
        "remote unauthorized",
        HostErrors.Data(new JsonObject { ["reason"] = reason }));

    public static RpcException PortInUse(int port) =>
        new(HostErrors.InvalidParams("port", "inUse"));

    public static RpcException OutOfRange(string field) =>
        new(HostErrors.InvalidParams(field, "outOfRange"));

    public static RpcException ListenFailed(string address, int port, int socketCode) =>
        new(RpcErrorCode.InternalServerError, "listen failed",
            HostErrors.Data(new JsonObject { ["detail"] = $"не удалось слушать {address}:{port} (socket {socketCode})" }));
}
