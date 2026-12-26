using System.Net.WebSockets;
using System.Net.Sockets;
using System.Text;
using Rharness.Protocol;

namespace Rharness.Supervisor.Remote;

/// <summary>Циклы соединения: чтение кадров (фрагменты собираются до EndOfMessage), отправка очереди, корректное закрытие сокета.</summary>
public sealed partial class RemoteConnection
{
    private const int MaxMessageBytes = 4 * 1024 * 1024;
    private const int CloseGraceMs = 3000;

    private async Task ReceiveLoopAsync(CancellationToken ct)
    {
        var buffer = new byte[64 * 1024];
        using var message = new MemoryStream();
        while (_socket.State == WebSocketState.Open)
        {
            message.SetLength(0);
            WebSocketReceiveResult result;
            do
            {
                result = await _socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return; // ответим Close в finally RunAsync
                }

                if (result.MessageType == WebSocketMessageType.Text)
                {
                    message.Write(buffer, 0, result.Count);
                    if (message.Length > MaxMessageBytes)
                    {
                        Log($"клиент {ClientId}: сообщение больше {MaxMessageBytes} байт — закрываю");
                        return;
                    }
                }
            }
            while (!result.EndOfMessage);

            if (result.MessageType != WebSocketMessageType.Text)
            {
                continue;
            }

            await HandleFrameAsync(Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length), ct).ConfigureAwait(false);
            if (_rejected)
            {
                return; // неудачный handshake: ответ уже в очереди — отправить и закрыть
            }
        }
    }

    private async Task SendLoopAsync(CancellationToken ct)
    {
        await foreach (var message in _outgoing.Reader.ReadAllAsync(ct).ConfigureAwait(false).ConfigureAwait(false))
        {
            var frame = Encoding.UTF8.GetBytes(RpcFraming.Encode(message).TrimEnd('\n'));
            await _socket.SendAsync(new ArraySegment<byte>(frame), WebSocketMessageType.Text, endOfMessage: true, ct).ConfigureAwait(false);
        }
    }

    private void Enqueue(RpcMessage message) => _outgoing.Writer.TryWrite(message);

    /// <summary>Дождаться, пока уйдёт неотправленное (ответ на неудачный handshake), — не дольше 5 с.</summary>
    private static async Task DrainAsync(Task sending)
    {
        try
        {
            await sending.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // отменено (disable) или клиент ушёл — сокет закрывается в любом случае
        }
    }

    private async Task CloseSocketAsync()
    {
        try
        {
            if (_socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(CloseGraceMs));
                await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "closed", timeout.Token).ConfigureAwait(false);
            }
        }
        catch (Exception)
        {
            // клиент уже ушёл
        }

        _socket.Dispose();
    }

    private void Log(string message) => _runtime.Log?.WriteLine($"rharness-supervisor: remote: {message}");
}
