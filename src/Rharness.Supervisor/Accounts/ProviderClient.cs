using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Rharness.Supervisor.Accounts;

/// <summary>
/// HTTP к провайдеру по ключу (features 4.3, 4.5): <c>ValidateAsync</c> — <c>GET {base}/v1/models?limit=1</c>
/// (OpenAI: <c>{base}/models?limit=1</c>): 200 рабочий, 401/403 протух, остальное и неполадки сети — «ошибка проверки»
/// с причиной; <c>ListModelsAsync</c> — тот же эндпоинт без ограничения, <c>data[].id</c> (+ <c>display_name</c>),
/// отсортирован по id. Ключ — только в заголовке запроса, в сообщения не попадает. Список — с кэшем на 10 минут
/// (ProviderClient.Cache.cs). <see cref="Func{HttpClient}"/> — как у <see cref="ClaudeAccountProvider"/>: в тестах фейк.
/// </summary>
public sealed partial class ProviderClient(Func<HttpClient> httpClientFactory)
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    public const string AnthropicVersionHeader = "anthropic-version";

    public const string AnthropicVersion = "2023-06-01";

    public const string ApiKeyHeader = "x-api-key";

    public const string BearerScheme = "Bearer";

    /// <summary>Anthropic отдаёт 20 моделей на страницу по умолчанию — просим столько, сколько влезает; одной страницы хватает.</summary>
    public const int ListLimit = 1000;

    private const int DetailLength = 300;

    public async Task<AccountValidation> ValidateAsync(AccountProvider provider, string? baseUrl, string secret, CancellationToken cancellationToken) =>
        await ValidateAsync(ProviderEndpoints.For(provider, ProviderEndpoints.EffectiveBaseUrl(provider, baseUrl)), secret, cancellationToken).ConfigureAwait(false);

    /// <summary>Тот же запрос по готовому эндпоинту (native-ключ из env: адрес и схема — из переменных окружения).</summary>
    public async Task<AccountValidation> ValidateAsync(ProviderEndpoint endpoint, string secret, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await SendAsync(endpoint, secret, endpoint.ModelsPath + "?limit=1", HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            return FromHttpStatus((int)response.StatusCode);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new AccountValidation(AccountStatus.Error, Tail(ProviderEndpoints.Reason(ex, Timeout)), DateTimeOffset.UtcNow);
        }
    }

    /// <summary>Список моделей сейчас, без кэша; не 2xx — <see cref="ProviderHttpException"/> с кодом и хвостом тела.</summary>
    public Task<IReadOnlyList<ProviderModel>> ListModelsAsync(AccountProvider provider, string? baseUrl, string secret, CancellationToken cancellationToken) =>
        ListModelsAsync(ProviderEndpoints.For(provider, ProviderEndpoints.EffectiveBaseUrl(provider, baseUrl)), secret, cancellationToken);

    public async Task<IReadOnlyList<ProviderModel>> ListModelsAsync(ProviderEndpoint endpoint, string secret, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(endpoint, secret, endpoint.ModelsPath + "?limit=" + ListLimit, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new ProviderHttpException(endpoint.Provider, (int)response.StatusCode, Tail(body));
        }

        return ParseModels(body);
    }

    private async Task<HttpResponseMessage> SendAsync(ProviderEndpoint endpoint, string secret, string pathAndQuery, HttpCompletionOption completion, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint.BaseUrl + pathAndQuery);
        if (endpoint.Bearer)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue(BearerScheme, secret);
        }
        else
        {
            request.Headers.Add(ApiKeyHeader, secret);
        }

        if (endpoint.AnthropicFamily)
        {
            request.Headers.Add(AnthropicVersionHeader, AnthropicVersion);
        }

        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        using var client = httpClientFactory();
        return await client.SendAsync(request, completion, timeout.Token).ConfigureAwait(false);
    }

    private static AccountValidation FromHttpStatus(int status) => status switch
    {
        200 => new(AccountStatus.Valid, $"HTTP {status}", DateTimeOffset.UtcNow),
        401 or 403 => new(AccountStatus.Invalid, $"Ключ отклонён (HTTP {status}).", DateTimeOffset.UtcNow),
        _ => new(AccountStatus.Error, $"Сервер ответил HTTP {status}.", DateTimeOffset.UtcNow),
    };

    /// <summary><c>{"data":[{"id":"…","display_name":"…"}]}</c> — форма Anthropic и OpenAI; отсортировано по id, без повторов.</summary>
    internal static IReadOnlyList<ProviderModel> ParseModels(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object
            || !document.RootElement.TryGetProperty("data", out var data)
            || data.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("Провайдер ответил без списка data[].");
        }

        return data.EnumerateArray()
            .Select(item => new ProviderModel(
                item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String ? id.GetString()! : string.Empty,
                item.ValueKind == JsonValueKind.Object && item.TryGetProperty("display_name", out var name) && name.ValueKind == JsonValueKind.String ? name.GetString() : null))
            .Where(model => model.Id.Length > 0)
            .DistinctBy(model => model.Id, StringComparer.Ordinal)
            .OrderBy(model => model.Id, StringComparer.Ordinal)
            .ToArray();
    }

    private static string Tail(string text) => text.Length <= DetailLength ? text : text[..DetailLength] + "…";
}

/// <summary>Список моделей не получился: код HTTP и хвост тела — для пояснения в UI. Ключа в нём нет.</summary>
public sealed class ProviderHttpException(AccountProvider provider, int statusCode, string? bodyTail)
    : Exception($"Провайдер {provider} ответил HTTP {statusCode} на запрос списка моделей.")
{
    public AccountProvider Provider { get; } = provider;

    public int StatusCode { get; } = statusCode;

    public string? BodyTail { get; } = bodyTail;
}
