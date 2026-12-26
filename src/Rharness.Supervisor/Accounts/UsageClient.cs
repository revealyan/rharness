using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Rharness.Supervisor.Accounts;

/// <summary>Откуда взяты окна лимита: REST подписки Claude по OAuth-токену родного конфига, квота Z.ai по ключу аккаунта, или источника нет (ключ Anthropic API — спросить нечего).</summary>
public enum UsageProvider
{
    Oauth,
    Zai,
    None,
}

/// <summary>Одно окно лимита: наша цифра <see cref="UsedPct"/> (0–100) и их <see cref="Utilization"/>, когда отличается.</summary>
public sealed record PlanUsageWindow(double UsedPct, DateTime? ResetsAt = null, double? Utilization = null);

/// <summary>Лимиты плана аккаунта (features 1.24): два окна, источник, когда спросили; неудача — <see cref="Error"/> человекочитаемо, без секретов, а не исключение.</summary>
public sealed record PlanUsage(PlanUsageWindow? FiveHour, PlanUsageWindow? Weekly, UsageProvider Source, DateTimeOffset? FetchedAt, string? Error = null)
{
    /// <summary>Спрашивать нечего (ключ Anthropic API, не Z.ai): окон нет, ошибки нет.</summary>
    public static PlanUsage NoSource { get; } = new(null, null, UsageProvider.None, null, null);
}

/// <summary>
/// Лимиты плана провайдера (R0.8c, docs/references-2/limits.md): Z.ai — <c>GET {origin}/api/monitor/usage/quota/limit</c>
/// с Bearer-ключом аккаунта (формат — плагин glm-plan-usage; проверено живьём 2026-12-26, разбор — UsageClient.Parsing.cs);
/// Claude-подписка — недокументированный <c>GET api.anthropic.com/api/oauth/usage</c> по access-токену из
/// <c>~/.claude/.credentials.json</c> с <c>User-Agent: claude-code/&lt;версия&gt;</c> (без него — агрессивный rate limit;
/// сам эндпоинт троттлится: ~5 запросов на токен, безопасно раз в 180 с). Секрет — только в заголовке, в исключения и
/// сообщения не попадает. Неудача — <see cref="PlanUsage.Error"/>, не исключение (кроме отмены).
/// <see cref="Func{HttpClient}"/> — как у <see cref="ProviderClient"/>; кэш — UsageClient.Cache.cs.
/// </summary>
public sealed partial class UsageClient(Func<HttpClient> httpClientFactory)
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    public const string OAuthUsageUrl = "https://api.anthropic.com/api/oauth/usage";

    public const string OAuthBetaHeader = "anthropic-beta";

    public const string OAuthBeta = "oauth-2025-04-20";

    public const string ZaiQuotaPath = "/api/monitor/usage/quota/limit";

    public const string ClaudeCodeUserAgent = "claude-code/";

    public async Task<PlanUsage> FetchZaiAsync(string origin, string key, CancellationToken cancellationToken)
    {
        var at = DateTimeOffset.UtcNow;
        using var request = new HttpRequestMessage(HttpMethod.Get, origin.TrimEnd('/') + ZaiQuotaPath);
        request.Headers.Authorization = new AuthenticationHeaderValue(ProviderClient.BearerScheme, key);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return await FetchAsync(request, UsageProvider.Zai, json => ParseZai(json, at), at, cancellationToken).ConfigureAwait(false);
    }

    public async Task<PlanUsage> FetchOAuthAsync(string accessToken, string harnessVersion, CancellationToken cancellationToken)
    {
        var at = DateTimeOffset.UtcNow;
        using var request = new HttpRequestMessage(HttpMethod.Get, OAuthUsageUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue(ProviderClient.BearerScheme, accessToken);
        request.Headers.TryAddWithoutValidation(OAuthBetaHeader, OAuthBeta);
        request.Headers.TryAddWithoutValidation("User-Agent", ClaudeCodeUserAgent + harnessVersion);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return await FetchAsync(request, UsageProvider.Oauth, json => ParseOAuth(json, at), at, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Origin для монитор-эндпоинта Z.ai по base URL аккаунта: <c>https://api.z.ai/api/anthropic</c> → <c>https://api.z.ai</c>; не Z.ai / Zhipu — null.</summary>
    public static string? ZaiOrigin(string? baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl) || !Uri.TryCreate(baseUrl.TrimEnd('/'), UriKind.Absolute, out var uri))
        {
            return null;
        }

        var host = uri.Host.ToLowerInvariant();
        return host == "api.z.ai" || host.EndsWith(".z.ai", StringComparison.Ordinal) || host.EndsWith("bigmodel.cn", StringComparison.Ordinal)
            ? uri.GetLeftPart(UriPartial.Authority)
            : null;
    }

    private async Task<PlanUsage> FetchAsync(HttpRequestMessage request, UsageProvider source, Func<string, PlanUsage> parse, DateTimeOffset at, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(Timeout);
            using var client = httpClientFactory();
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new PlanUsage(null, null, source, at, Reason((int)response.StatusCode, source));
            }

            return parse(await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new PlanUsage(null, null, source, at, ProviderEndpoints.Reason(ex, Timeout));
        }
    }

    private static string Reason(int status, UsageProvider source) => status switch
    {
        401 or 403 => source == UsageProvider.Oauth
            ? $"Claude отклонил токен (HTTP {status}) — откройте Claude Code, он обновит вход."
            : $"Ключ отклонён (HTTP {status}).",
        429 => "Слишком много запросов (HTTP 429) — попробуйте позже.",
        _ => $"Сервер ответил HTTP {status}.",
    };
}
