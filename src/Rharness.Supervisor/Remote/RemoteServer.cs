using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;

namespace Rharness.Supervisor.Remote;

/// <summary>
/// Сервер прямого доступа (раздел 15) на <see cref="TcpListener"/>: <c>GET /</c> — страница <c>Remote/www</c> из ресурсов
/// сборки (+ app.js, style.css), <c>GET /ws</c> — апгрейд до WebSocket и <see cref="RemoteConnection"/>. ? решение дочки:
/// TcpListener, а не HttpListener — тот для LAN-адресов требует urlacl / администратора (http.sys: «Access is denied» у
/// обычного пользователя), а рамки WebSocket (RFC 6455) делает BCL — <see cref="WebSocket.CreateFromStream"/>.
/// Одно соединение — одна задача; медленный клиент не мешает остальным. Пока не запущен — нет ни сокетов, ни циклов.
/// </summary>
public sealed class RemoteServer(RemoteRuntime runtime, RemoteHub hub) : IAsyncDisposable
{
    private static readonly TimeSpan HeadTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(30);

    /// <summary>Странице — только свои файлы и своя связь; инлайн-скриптов нет.</summary>
    private const string ContentSecurityPolicy =
        "default-src 'self'; connect-src 'self' ws: wss:; script-src 'self'; style-src 'self'; base-uri 'none'; form-action 'none'";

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

    private async Task ServeAsync(TcpClient client, CancellationToken ct)
    {
        var endPoint = client.Client.RemoteEndPoint?.ToString() ?? "?";
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(HeadTimeout);
            var stream = client.GetStream();
            var head = await RemoteHttp.ReadHeadAsync(stream, timeout.Token).ConfigureAwait(false);
            if (head is null)
            {
                await WriteAsync(stream, RemoteHttp.Text(400, "Bad Request", "bad request"), ct).ConfigureAwait(false);
                return;
            }

            var request = HttpRequestHead.Parse(head);
            switch (request)
            {
                case { Method: "GET", Path: "/ws" or "/ws/" } when RemoteHttp.IsWebSocketUpgrade(request):
                    await UpgradeAsync(stream, request, endPoint, ct).ConfigureAwait(false);
                    return;
                case { Method: "GET", Path: "/ws" or "/ws/" }:
                    await WriteAsync(stream, RemoteHttp.Text(426, "Upgrade Required", "websocket required", allow: "GET"), ct).ConfigureAwait(false);
                    return;
                case { Method: "GET" or "HEAD" }:
                    await ServeFileAsync(stream, request.Path, request.Method == "HEAD", ct).ConfigureAwait(false);
                    return;
                default:
                    await WriteAsync(stream, RemoteHttp.Text(405, "Method Not Allowed", "GET only", allow: "GET, HEAD"), ct).ConfigureAwait(false);
                    return;
            }
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or OperationCanceledException or FormatException)
        {
            // клиент ушёл, не дождался или прислал не HTTP — соединение закрывается с клиентом
        }
        finally
        {
            client.Dispose();
        }
    }

    private async Task ServeFileAsync(NetworkStream stream, string path, bool headOnly, CancellationToken ct)
    {
        var name = path is "/" ? "index.html" : path.TrimStart('/');
        var bytes = StaticFiles.Get(name);
        var response = bytes is null
            ? RemoteHttp.Text(404, "Not Found", "not found")
            : RemoteHttp.Response(200, "OK", RemoteHttp.ContentType(name), bytes, headOnly: headOnly, extraHeaders: "Content-Security-Policy: " + ContentSecurityPolicy + "\r\n");
        await WriteAsync(stream, response, ct).ConfigureAwait(false);
    }

    private async Task UpgradeAsync(NetworkStream stream, HttpRequestHead request, string endPoint, CancellationToken ct)
    {
        var accept = RemoteHttp.WebSocketAccept(request.Header("Sec-WebSocket-Key")!);
        await stream.WriteAsync(RemoteHttp.SwitchingProtocols(accept), ct).ConfigureAwait(false);
        var socket = WebSocket.CreateFromStream(stream, isServer: true, subProtocol: null, KeepAlive);
        await new RemoteConnection(socket, runtime, endPoint).RunAsync(ct).ConfigureAwait(false);
    }

    private static async Task WriteAsync(Stream stream, byte[] bytes, CancellationToken ct)
    {
        await stream.WriteAsync(bytes, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Файлы страницы — ресурсы сборки (<c>rharness.www.&lt;имя&gt;</c>, csproj); отдаём только по белому списку имён.</summary>
    public static class StaticFiles
    {
        public static readonly string[] Names = ["index.html", "app.js", "style.css"];

        private static readonly ConcurrentDictionary<string, byte[]> Cache = new(StringComparer.Ordinal);

        public static byte[]? Get(string name)
        {
            if (!Names.Contains(name, StringComparer.Ordinal))
            {
                return null;
            }

            return Cache.GetOrAdd(name, static n =>
            {
                using var stream = typeof(RemoteServer).Assembly.GetManifestResourceStream("rharness.www." + n);
                if (stream is null)
                {
                    return [];
                }

                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                return copy.ToArray();
            }) is { Length: > 0 } bytes ? bytes : null;
        }
    }
}
