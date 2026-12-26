using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Remote;

/// <summary>Входящий кадр → сообщение: handshake первым, ответы на наши запросы — в исходящие вызовы, остальное — роутеру.</summary>
public sealed partial class RemoteConnection
{
    private async Task HandleFrameAsync(string text, CancellationToken ct)
    {
        RpcMessage? message;
        try
        {
            message = RpcFraming.Decode(text);
        }
        catch (JsonException)
        {
            Enqueue(RpcMessage.Failure(null, RpcError.ParseError()));
            return;
        }
        catch (InvalidOperationException)
        {
            Enqueue(RpcMessage.Failure(null, RpcError.InvalidRequest()));
            return;
        }

        if (message is null)
        {
            return;
        }

        if (!IsHandshaken)
        {
            Handshake(message);
            return;
        }

        // id без method — подтверждение нашего approval/request (гигиена JSON-RPC; решение идёт approval/respond)
        if (message.Id is not null && message.Method is null)
        {
            _runtime.Outbound.HandleResponse(message);
            return;
        }

        if (await _runtime.Router.HandleAsync(message, ct).ConfigureAwait(false) is { } response)
        {
            Enqueue(response);
        }
    }

    /// <summary>
    /// Первое сообщение — <c>remote/handshake {token, clientInfo}</c>: неверный токен → -32050 и закрыть; не handshake → -32000
    /// и закрыть. Успех — в реестр (с этого момента клиент получает уведомления) и ответ <see cref="RemoteHandshakeResult"/>.
    /// </summary>
    private void Handshake(RpcMessage message)
    {
        if (message.Method != Methods.RemoteHandshake || message.Id is not { } id)
        {
            Log($"клиент {ClientId} ({_endPoint}): первое сообщение не remote/handshake — закрываю");
            Enqueue(RpcMessage.Failure(message.Id, HostErrors.NotInitialized()));
            _rejected = true;
            return;
        }

        var parms = message.Params?.Deserialize(ProtocolJson.Wire.RemoteHandshakeParams);
        if (parms?.ClientInfo is null)
        {
            Enqueue(RpcMessage.Failure(id, HostErrors.InvalidParams("clientInfo", "missing")));
            _rejected = true;
            return;
        }

        if (!RemoteToken.Matches(parms.Token, _runtime.Token))
        {
            Log($"клиент {ClientId} ({_endPoint}): handshake с неверным токеном — закрываю");
            Enqueue(RpcMessage.Failure(id, RemoteErrors.Unauthorized("badToken")));
            _rejected = true;
            return;
        }

        ClientName = parms.ClientInfo.Name;
        _handshaken = 1;
        _runtime.Hub.Add(this);
        Enqueue(RpcMessage.Success(id, JsonSerializer.SerializeToElement(
            new RemoteHandshakeResult(ClientId, ProtocolInfo.Version, SupervisorInfo.Version, _runtime.Router.AllowStart),
            ProtocolJson.Wire.RemoteHandshakeResult)));
        Log($"клиент {ClientId} {ClientName} {parms.ClientInfo.Version} ({_endPoint}) подключился");
    }
}
