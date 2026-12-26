using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Rharness.Protocol;
using Rharness.Supervisor.Tests.Host;

namespace Rharness.Supervisor.Tests.Remote;

/// <summary>
/// «Телефон» в тестах: настоящий <see cref="ClientWebSocket"/> к серверу remote; кадр — строка. Ответы сопоставляются по id,
/// уведомления и запросы супервизора (approval/request) — в очередь по порядку. <see cref="Closed"/> завершается, когда сервер
/// закрыл соединение.
/// </summary>
internal sealed class PhoneClient : IAsyncDisposable
{
    private readonly ClientWebSocket _socket = new();
    private readonly Channel<RpcMessage> _push = Channel.CreateUnbounded<RpcMessage>();
    private readonly Dictionary<long, TaskCompletionSource<RpcMessage>> _calls = [];
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object _gate = new();

    public string? ClientId { get; private set; }

    public Task Closed => _closed.Task;

    /// <summary>Статус Close-кадра от сервера (null — закрылся сам или оборвался без кадра).</summary>
    public WebSocketCloseStatus? CloseStatus { get; private set; }

    public static async Task<PhoneClient> ConnectAsync(Uri baseUri, CancellationToken ct)
    {
        var phone = new PhoneClient();
        var ws = new UriBuilder(baseUri) { Scheme = "ws", Path = "/ws" }.Uri;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        await phone._socket.ConnectAsync(ws, timeout.Token);
        _ = phone.ReceiveLoopAsync(ct);
        return phone;
    }

    /// <summary>Отправить кадр как есть (handshake с любым токеном, подтверждение запроса).</summary>
    public Task SendAsync(RpcMessage message, CancellationToken ct) =>
        _socket.SendAsync(Encoding.UTF8.GetBytes(RpcFraming.Encode(message).TrimEnd('\n')), WebSocketMessageType.Text, endOfMessage: true, ct);

    /// <summary>Запрос и ожидание ответа по id; ожидание регистрируется до отправки, чтобы ответ не обогнал нас.</summary>
    public async Task<RpcMessage> CallRawAsync(long id, string method, JsonElement? parms = null)
    {
        var pending = Pending(id);
        await SendAsync(RpcMessage.Request(id, method, parms ?? RpcMessage.EmptyObject), RemoteTestSetup.Ct);
        return await pending.Task.WaitAsync(TimeSpan.FromSeconds(10), RemoteTestSetup.Ct);
    }

    /// <summary>handshake с токеном; ответ (успех или ошибка) — как есть.</summary>
    public Task<RpcMessage> HandshakeAsync(string token, string name = "phone") =>
        CallRawAsync(1, Methods.RemoteHandshake, HostTest.Element($$$"""{"token":"{{{token}}}","clientInfo":{"name":"{{{name}}}","version":"1"}}"""));

    public async Task<RemoteHandshakeResult> ConnectHandshakenAsync(string token)
    {
        var hello = await HandshakeAsync(token);
        Assert.Null(hello.Error);
        var result = hello.Result!.Value.Deserialize(ProtocolJson.Wire.RemoteHandshakeResult)!;
        ClientId = result.ClientId;
        return result;
    }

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

    /// <summary>Следующее, что прислал сервер без спроса: уведомление или запрос (approval/request).</summary>
    public async Task<RpcMessage> NextPushAsync(CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        return await _push.Reader.ReadAsync(timeout.Token);
    }

    public async Task<SessionEvent> NextEventAsync(CancellationToken ct)
    {
        var message = await NextPushAsync(ct);
        Assert.Equal(Methods.SessionEvent, message.Method);
        return message.Params!.Value.Deserialize(ProtocolJson.Wire.SessionEvent)!;
    }

    /// <summary>Следующее событие нужного вида (остальные в очереди пропускаются): насос шлёт и processState, и userMessage.</summary>
    public async Task<SessionEvent> NextEventOfKindAsync(string kind, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        while (true)
        {
            var message = await _push.Reader.ReadAsync(timeout.Token);
            if (message.Method == Methods.SessionEvent && message.Params!.Value.GetProperty("kind").GetString() == kind)
            {
                return message.Params.Value.Deserialize(ProtocolJson.Wire.SessionEvent)!;
            }
        }
    }

    /// <summary>Следующий кадр с этим методом (например, <c>approval/request</c>).</summary>
    public async Task<RpcMessage> NextPushOfMethodAsync(string method, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        while (true)
        {
            var message = await _push.Reader.ReadAsync(timeout.Token);
            if (message.Method == method)
            {
                return message;
            }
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

    public async ValueTask DisposeAsync()
    {
        _socket.Abort();
        _socket.Dispose();
        await Task.CompletedTask;
    }
}
