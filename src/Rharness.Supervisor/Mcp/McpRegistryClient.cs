using System.Net;
using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Supervisor.Mcp;

/// <summary>
/// Клиент публичного реестра MCP (<c>registry.modelcontextprotocol.io/v0</c>): страница поиска и одна запись
/// (<c>/servers/{name}/versions/{version}</c>, имя кодируется в пути — слэши как <c>%2F</c>; <c>latest</c> — последняя).
/// Кэш ответов на 5 минут по ключу запроса; таймаут 10 с на запрос. Любая неудача — -32040 <c>{reason, detail}</c>,
/// незнакомое имя — -32041 (реестр ответил 404 «Server not found»).
/// </summary>
public sealed class McpRegistryClient(Func<HttpClient> http, TimeSpan? timeout = null, Func<DateTimeOffset>? clock = null)
{
    public const string BaseAddress = "https://registry.modelcontextprotocol.io/v0/servers";

    /// <summary>Реестр отдаёт HTML без явного <c>accept: application/json</c>.</summary>
    public const string AcceptHeader = "application/json";

    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    public static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);

    private const int PageSize = 30;

    private readonly TimeSpan timeout = timeout ?? DefaultTimeout;

    private readonly Func<DateTimeOffset> clock = clock ?? (() => DateTimeOffset.UtcNow);

    private readonly object gate = new();

    private readonly Dictionary<string, (DateTimeOffset At, McpRegistryResult Page, McpRegistryEntry? Entry)> cache = new(StringComparer.Ordinal);

    public async Task<McpRegistryResult> SearchAsync(string? query, string? cursor, CancellationToken ct)
    {
        var key = $"search|{query}|{cursor}";
        if (TryGet(key, out var cached))
        {
            return cached.Page;
        }

        var page = await FetchAsync(key, SearchUrl(query, cursor), McpRegistryParser.ParsePage, notFound: null, ct);
        return page.Page;
    }

    public async Task<McpRegistryEntry> GetAsync(string id, string version, CancellationToken ct)
    {
        var key = $"get|{id}|{version}";
        if (TryGet(key, out var cached))
        {
            return cached.Entry!;
        }

        var found = await FetchAsync(key, $"{BaseAddress}/{Uri.EscapeDataString(id)}/versions/{Uri.EscapeDataString(version)}", McpRegistryParser.ParseSingle, notFound: id, ct);
        return found.Entry!;
    }

    private static string SearchUrl(string? query, string? cursor) =>
        $"{BaseAddress}?limit={PageSize}&version=latest"
        + (string.IsNullOrWhiteSpace(query) ? string.Empty : "&search=" + Uri.EscapeDataString(query))
        + (string.IsNullOrEmpty(cursor) ? string.Empty : "&cursor=" + Uri.EscapeDataString(cursor));

    private bool TryGet(string key, out (DateTimeOffset At, McpRegistryResult Page, McpRegistryEntry? Entry) entry)
    {
        lock (gate)
        {
            if (cache.TryGetValue(key, out entry) && clock() - entry.At < CacheTtl)
            {
                return true;
            }

            cache.Remove(key);
            return false;
        }
    }

    private async Task<(McpRegistryResult Page, McpRegistryEntry? Entry)> FetchAsync(string key, string url, Func<JsonDocument, object> parse, string? notFound, CancellationToken ct)
    {
        (McpRegistryResult Page, McpRegistryEntry? Entry) parsed;
        try
        {
            using var client = http();
            using var limited = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limited.CancelAfter(timeout);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("accept", AcceptHeader);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limited.Token);
            if (response.StatusCode == HttpStatusCode.NotFound && notFound is not null)
            {
                throw RegistryErrors.NotFound(notFound, RegistryErrors.McpServer);
            }

            if (!response.IsSuccessStatusCode)
            {
                throw RegistryErrors.McpRegistryUnavailable($"http{(int)response.StatusCode}", response.ReasonPhrase);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(limited.Token);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: limited.Token);
            parsed = parse(document) switch
            {
                McpRegistryEntry entry => (new McpRegistryResult([entry]), entry),
                McpRegistryResult page => (page, null),
                _ => throw RegistryErrors.McpRegistryUnavailable("invalidResponse", url),
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw RegistryErrors.McpRegistryUnavailable("timeout", $"нет ответа за {timeout.TotalSeconds:0.#} с");
        }
        catch (HttpRequestException e)
        {
            throw RegistryErrors.McpRegistryUnavailable("network", e.Message);
        }
        catch (JsonException e)
        {
            throw RegistryErrors.McpRegistryUnavailable("invalidResponse", e.Message);
        }

        lock (gate)
        {
            cache[key] = (clock(), parsed.Page, parsed.Entry);
        }

        return parsed;
    }
}
