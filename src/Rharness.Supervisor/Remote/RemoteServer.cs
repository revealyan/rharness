using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;

namespace Rharness.Supervisor.Remote;

/// <summary>
/// Сервер прямого доступа (раздел 15) на <see cref="TcpListener"/>: <c>GET /</c> — страница из <see cref="RemoteStaticFiles"/>,
/// <c>GET /ws</c> — апгрейд до WebSocket и <see cref="RemoteConnection"/>. ? решение дочки: TcpListener, а не HttpListener —
/// тот для LAN-адресов требует urlacl / администратора (http.sys: «Access is denied» у обычного пользователя), а рамки
/// WebSocket (RFC 6455) делает BCL — <see cref="WebSocket.CreateFromStream"/>. Одно соединение — одна задача; медленный клиент
/// не мешает остальным. Пока не запущен — нет ни сокетов, ни циклов.
/// </summary>
public sealed partial class RemoteServer(RemoteRuntime runtime, RemoteHub hub) : IAsyncDisposable
{
    private static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(30);

    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptLoop;

    public int Port { get; private set; }

    public IPAddress Address { get; private set; } = IPAddress.Any;

    /// <summary>Слушать; порт 0 — ОС выберет свободный (итог — <see cref="Port"/>). <see cref="SocketException"/> — порт занят и т.п.</summary>
    public void Start(IPAddress address, int port)
    {
        var listener = new TcpListener(address, port);
        listener.Start(backlog: 16);
        Address = address;
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _listener = listener;
        _cts = new CancellationTokenSource();
        _acceptLoop = AcceptLoopAsync(listener, _cts.Token);
    }

    public async Task StopAsync()
    {
        _cts?.Cancel();
        _listener?.Stop();
        if (_acceptLoop is { } loop)
        {
            try
            {
                await loop.ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Stop() рвёт ожидание accept — цикл уже вышел
            }
        }

        hub.CloseAll();
        _cts?.Dispose();
        _listener = null;
        _cts = null;
        _acceptLoop = null;
    }

    public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);

    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException)
            {
                return; // Stop() во время ожидания
            }

            _ = Task.Run(() => ServeAsync(client, ct), CancellationToken.None);
        }
    }
}
