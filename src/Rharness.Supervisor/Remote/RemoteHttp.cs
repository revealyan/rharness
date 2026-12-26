using System.Security.Cryptography;
using System.Text;

namespace Rharness.Supervisor.Remote;

/// <summary>Первая строка запроса и заголовки — сколько нужно серверу remote: метод, путь, Upgrade (RFC 6455 §4.2).</summary>
public sealed record HttpRequestHead(string Method, string Path, IReadOnlyDictionary<string, string> Headers)
{
    public const int MaxBytes = 16 * 1024;

    /// <summary>Заголовок без учёта регистра; имя в словаре — в нижнем регистре.</summary>
    public string? Header(string name) => Headers.TryGetValue(name.ToLowerInvariant(), out var value) ? value : null;

    public static HttpRequestHead Parse(string head)
    {
        var lines = head.Replace("\r\n", "\n").Split('\n');
        var first = lines[0].Split(' ');
        if (first.Length != 3 || !first[2].StartsWith("HTTP/1", StringComparison.Ordinal))
        {
            throw new FormatException("не HTTP/1.x");
        }

        var headers = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in lines.Skip(1))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }

            headers[line[..colon].Trim().ToLowerInvariant()] = line[(colon + 1)..].Trim();
        }

        var target = first[1];
        var query = target.IndexOf('?');
        return new HttpRequestHead(first[0], query < 0 ? target : target[..query], headers);
    }
}

/// <summary>Минимальный HTTP/1.1 для страницы remote: чтение головы запроса, ответы с закрытием соединения, апгрейд до WebSocket.</summary>
public static class RemoteHttp
{
    private const string WebSocketGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

    /// <summary>Голова до пустой строки; читаем по байту, чтобы не захватить байты кадров WebSocket, которые пойдут следом.</summary>
    public static async Task<string?> ReadHeadAsync(Stream stream, CancellationToken ct)
    {
        var buffer = new byte[HttpRequestHead.MaxBytes];
        var filled = 0;
        var one = new byte[1];
        while (filled < buffer.Length)
        {
            if (await stream.ReadAsync(one, ct).ConfigureAwait(false) == 0)
            {
                return null;
            }

            buffer[filled++] = one[0];
            if (filled >= 4 && buffer[filled - 4] == '\r' && buffer[filled - 3] == '\n' && buffer[filled - 2] == '\r' && buffer[filled - 1] == '\n')
            {
                return Encoding.ASCII.GetString(buffer, 0, filled);
            }
        }

        return null;
    }

    public static bool IsWebSocketUpgrade(HttpRequestHead head) =>
        string.Equals(head.Header("Upgrade"), "websocket", StringComparison.OrdinalIgnoreCase) && head.Header("Sec-WebSocket-Key") is { Length: > 0 };

    public static string WebSocketAccept(string key) =>
        Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + WebSocketGuid)));

    public static byte[] SwitchingProtocols(string accept) => Encoding.ASCII.GetBytes(
        "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");

    public static string ContentType(string path) => Path.GetExtension(path) switch
    {
        ".html" => "text/html; charset=utf-8",
        ".js" => "text/javascript; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        _ => "application/octet-stream",
    };

    /// <summary>Ответ и закрытие: страница — три файла, держать соединение незачем. <paramref name="headOnly"/> — для HEAD.</summary>
    public static byte[] Response(int status, string reason, string contentType, byte[] body, string? allow = null, bool headOnly = false, string? extraHeaders = null)
    {
        var head = new StringBuilder()
            .Append("HTTP/1.1 ").Append(status).Append(' ').Append(reason).Append("\r\n")
            .Append("Content-Type: ").Append(contentType).Append("\r\n")
            .Append("Content-Length: ").Append(body.Length).Append("\r\n")
            .Append("Cache-Control: no-store\r\n")
            .Append("X-Content-Type-Options: nosniff\r\n")
            .Append("Referrer-Policy: no-referrer\r\n")
            .Append("Connection: close\r\n");
        if (allow is not null)
        {
            head.Append("Allow: ").Append(allow).Append("\r\n");
        }

        if (extraHeaders is not null)
        {
            head.Append(extraHeaders);
        }

        head.Append("\r\n");
        var bytes = Encoding.ASCII.GetBytes(head.ToString());
        return headOnly ? bytes : [.. bytes, .. body];
    }

    public static byte[] Text(int status, string reason, string text, string? allow = null) =>
        Response(status, reason, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(text), allow);
}
