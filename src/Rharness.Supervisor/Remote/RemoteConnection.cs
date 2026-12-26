using System.Buffers.Text;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Remote;

/// <summary>Что нужно соединению от текущего включения remote: токен, роутер, исходящие вызовы (ответы на approval/request), реестр, лог.</summary>
public sealed record RemoteRuntime(string Token, RemoteRouter Router, OutboundCalls Outbound, RemoteHub Hub, TextWriter? Log);

/// <summary>
/// Одно WebSocket-соединение телефона (раздел 15): первое сообщение — <c>remote/handshake</c> с токеном (иначе -32000 / -32050
/// и закрыть; Handshake.cs); дальше JSON-RPC текстовыми кадрами, строка на кадр — через <see cref="RemoteRouter"/>.
/// Входящие кадры — цикл чтения, исходящие (ответы и широковещательные уведомления) — очередь и цикл отправки (Loops.cs);
/// переполнение очереди или <see cref="CloseAsync"/> закрывают соединение. Как у <see cref="RpcHost"/>: обработчик не блокирует чтение.
/// </summary>
public sealed partial class RemoteConnection
{
    private const int OutgoingBacklog = 256;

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
}
