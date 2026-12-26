using System.Net.Sockets;
using System.Net.WebSockets;

namespace Rharness.Supervisor.Remote;

/// <summary>Одно TCP-соединение: голова запроса → страница / апгрейд / ошибка; страница — только свои файлы и своя связь, инлайн-скриптов нет.</summary>
public sealed partial class RemoteServer
{
    private static readonly TimeSpan HeadTimeout = TimeSpan.FromSeconds(15);

    private const string ContentSecurityPolicy =
        "default-src 'self'; connect-src 'self' ws: wss:; script-src 'self'; style-src 'self'; base-uri 'none'; form-action 'none'";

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

            switch (HttpRequestHead.Parse(head))
            {
                case { Method: "GET", Path: "/ws" or "/ws/" } request when RemoteHttp.IsWebSocketUpgrade(request):
                    await UpgradeAsync(stream, request, endPoint, ct).ConfigureAwait(false);
                    return;
                case { Method: "GET", Path: "/ws" or "/ws/" }:
                    await WriteAsync(stream, RemoteHttp.Text(426, "Upgrade Required", "websocket required", allow: "GET"), ct).ConfigureAwait(false);
                    return;
                case { Method: "GET" or "HEAD" } request:
                    await ServeFileAsync(stream, request.Path, request.Method == "HEAD", ct).ConfigureAwait(false);
                    return;
                default:
                    await WriteAsync(stream, RemoteHttp.Text(405, "Method Not Allowed", "GET only", allow: "GET, HEAD"), ct).ConfigureAwait(false);
                    return;
            }
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or OperationCanceledException or FormatException)
        {
            // клиент ушёл, не дождался или прислал не HTTP — соединение закрывается вместе с ним
        }
        finally
        {
            client.Dispose();
        }
    }

    private static async Task ServeFileAsync(NetworkStream stream, string path, bool headOnly, CancellationToken ct)
    {
        var name = path is "/" ? "index.html" : path.TrimStart('/');
        var csp = "Content-Security-Policy: " + ContentSecurityPolicy + "\r\n";
        var response = RemoteStaticFiles.Get(name) is { } bytes
            ? RemoteHttp.Response(200, "OK", RemoteHttp.ContentType(name), bytes, headOnly: headOnly, extraHeaders: csp)
            : RemoteHttp.Text(404, "Not Found", "not found");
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
}
