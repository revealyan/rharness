using System.Buffers.Text;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Remote;

/// <summary>Что нужно соединению от текущего включения remote: токен, роутер, исходящие вызовы (ответы на approval/request), реестр, лог.</summary>
public sealed record RemoteRuntime(string Token, RemoteRouter Router, OutboundCalls Outbound, RemoteHub Hub, TextWriter? Log);

/// <summary>
/// Одно WebSocket-соединение телефона (раздел 15): первое сообщение — <c>remote/handshake</c> с токеном (иначе -32000 / -32050
/// и закрыть); дальше JSON-RPC текстовыми кадрами, строка на кадр — через <see cref="RemoteRouter"/>. Входящие кадры — цикл чтения,
/// исходящие (ответы и широковещательные уведомления) — очередь и цикл отправки; переполнение очереди или <see cref="CloseAsync"/>
/// закрывают соединение. Циклы — как у <see cref="RpcHost"/>: обработчик не блокирует чтение.
/// </summary>
public sealed class RemoteConnection
{
    private const int MaxMessageBytes = 4 * 1024 * 1024;
    private const int OutgoingBacklog = 256;
    private const int CloseGraceMs = 3000;

    private readonly WebSocket _socket;
    private readonly RemoteRuntime _runtime;
    private readonly string _endPoint;
    private readonly CancellationTokenSource _closing = new();
    private readonly Channel<RpcMessage> _outgoing = Channel.CreateBounded<RpcMessage>(new BoundedChannelOptions(OutgoingBacklog)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true,
    });

    private int _handshaken;
    private bool _rejected;

    public RemoteConnection(WebSocket socket, RemoteRuntime runtime, string endPoint)
    {
        _socket = socket;
        _runtime = runtime;
        _endPoint = endPoint;
    }

    /// <summary>Id подключения — для <c>remote/revoke</c> и лога.</summary>
    public string ClientId { get; } = "c_" + Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(6));

    public string ClientName { get; private set; } = "?";

    public DateTime ConnectedAt { get; } = DateTime.UtcNow;

    public bool IsHandshaken => _handshaken == 1;

    /// <summary>В очередь исходящих; false — клиент не успевает читать (очередь полна), его закрывают.</summary>
    public bool TryEnqueue(RpcMessage message) => _outgoing.Writer.TryWrite(message);

    /// <summary>Закрыть соединение (revoke, disable, переполнение): циклы отменяются, сокет закрывается в finally <see cref="RunAsync"/>.</summary>
    public Task CloseAsync()
    {
        try
        {
            _closing.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // соединение уже доигрывает — не беда
        }

        return Task.CompletedTask;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _closing.Token);
        var sending = SendLoopAsync(linked.Token);
        try
        {
            await ReceiveLoopAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            // disable / revoke / остановка супервизора
        }
        catch (Exception e) when (e is WebSocketException or IOException or SocketException)
        {
            Log($"клиент {ClientId}: оборвался ({e.Message})");
        }
        finally
        {
            _runtime.Hub.Remove(this);
            _outgoing.Writer.TryComplete();
            await DrainAsync(sending).ConfigureAwait(false);
            await CloseSocketAsync().ConfigureAwait(false);
            _closing.Dispose();
            Log($"клиент {ClientId} {ClientName} ({_endPoint}) отключился");
        }
    }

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
                    return; // ответим Close в finally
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
                return;
            }
        }
    }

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

    private async Task SendLoopAsync(CancellationToken ct)
    {
        await foreach (var message in _outgoing.Reader.ReadAllAsync(ct).ConfigureAwait(false)
                           .ConfigureAwait(false))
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
            // отменено (disable) или клиент ушёл — закрываем сокет в любом случае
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
