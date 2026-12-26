using System.Net.WebSockets;
using System.Text;
using Rharness.Protocol;

namespace Rharness.Supervisor.Tests.Remote;

/// <summary>Цикл чтения «телефона»: кадры собираются до EndOfMessage, ответы — по id, остальное — в очередь; Close-кадр — как браузер, отвечаем Close.</summary>
internal sealed partial class PhoneClient
{
    private TaskCompletionSource<RpcMessage> Pending(long id)
    {
        lock (_gate)
        {
            if (!_calls.TryGetValue(id, out var pending))
            {
                pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
                _calls[id] = pending;
            }

            return pending;
        }
    }

    private async Task ReceiveLoopAsync(CancellationToken ct)
    {
        var buffer = new byte[64 * 1024];
        using var message = new MemoryStream();
        try
        {
            while (_socket.State == WebSocketState.Open)
            {
                message.SetLength(0);
                WebSocketReceiveResult result;
                do
                {
                    result = await _socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
                    message.Write(buffer, 0, result.Count);
                }
                while (!result.EndOfMessage);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    CloseStatus = result.CloseStatus; // как браузер: на Close отвечаем Close — сервер завершает handshake
                    _ = _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
                    break;
                }

                var incoming = RpcFraming.Decode(Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length));
                if (incoming is null)
                {
                    continue;
                }

                if (incoming.Id is { } id && incoming.Method is null)
                {
                    Pending(id).TrySetResult(incoming);
                }
                else
                {
                    _push.Writer.TryWrite(incoming);
                }
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException)
        {
            // сервер закрыл или тест останавливается
        }
        finally
        {
            _closed.TrySetResult();
        }
    }
}
