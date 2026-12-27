using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Фоновый микрозапрос к провайдеру аккаунта (features 2.7, R0.5c): Anthropic-совместимый <c>POST {base}/v1/messages</c>
/// с той же авторизацией, какой харнес ходит к провайдеру после материализации (<c>x-api-key</c> для anthropic, Bearer для
/// zai — <see cref="ProviderEndpoints"/>), маленькой моделью (<see cref="PickModel"/>) и коротким промптом: имя сессии
/// по первым репликам (≤ 30 токенов) или саммари для переноса (≤ 600). Неудача — <c>null</c>, не исключение: имя остаётся
/// из промпта, перенос идёт с фрагментом переписки. Ключ — только в заголовке, в исключения и сообщения не попадает.
/// <see cref="Func{HttpClient}"/> — как у <see cref="ProviderClient"/>; в тестах фейк.
/// </summary>
public sealed class TitleClient(Func<HttpClient> httpClientFactory)
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    public const string MessagesPath = "/v1/messages";

    public const int TitleMaxTokens = 30;

    public const int SummaryMaxTokens = 600;

    /// <summary>Один запрос к модели: текст первого блока <c>text</c>; не 2xx, ошибка в теле, сеть, пусто — <c>null</c>.</summary>
    public async Task<string?> CompleteAsync(ProviderEndpoint endpoint, string secret, string model, string system, string user, int maxTokens, CancellationToken cancellationToken)
    {
        if (endpoint.Provider == AccountProvider.Openai)
        {
            return null; // у OpenAI нет Anthropic-совместимого /v1/messages
        }

        var body = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = maxTokens,
            ["system"] = system,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = user }),
        };
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint.BaseUrl + MessagesPath) { Content = new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json") };
            if (endpoint.Bearer)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue(ProviderClient.BearerScheme, secret);
            }
            else
            {
                request.Headers.Add(ProviderClient.ApiKeyHeader, secret);
            }

            request.Headers.Add(ProviderClient.AnthropicVersionHeader, ProviderClient.AnthropicVersion);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(Timeout);
            using var client = httpClientFactory();
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeout.Token).ConfigureAwait(false);
            return response.IsSuccessStatusCode ? ParseText(await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false)) : null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return null; // таймаут нашего токена, сеть, битый JSON — имя не критично
        }
    }

    /// <summary><c>{"content":[{"type":"text","text":"…"}]}</c> — первый текстовый блок, краёв обрезаны; <c>{"type":"error"}</c> или без текста — null.</summary>
    public static string? ParseText(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object
            || !document.RootElement.TryGetProperty("content", out var content)
            || content.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var block in content.EnumerateArray())
        {
            if (block.ValueKind == JsonValueKind.Object && block.TryGetProperty("type", out var type) && type.GetString() == "text"
                && block.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(text.GetString()))
            {
                return text.GetString()!.Trim();
            }
        }

        return null;
    }

    /// <summary>Тиры Z.ai, которые для имени не берём: <c>flash</c> — бесплатный со своими лимитами и послабее в следовании промпту, <c>plus</c>/<c>max</c> — дорогие.</summary>
    private static readonly string[] ZaiSkippedTiers = ["flash", "plus", "max"];

    /// <summary>
    /// Самая дешёвая подходящая модель по имени из списка провайдера (ids отсортированы): anthropic — новейший haiku
    /// (последний по id из содержащих <c>haiku</c>), zai — <c>glm-4.5-air</c> (дешёвый тир 4.5; префикс — покрывает и <c>-airx</c>),
    /// иначе первая по списку без <c>flash</c>/<c>plus</c>/<c>max</c> (<see cref="ZaiSkippedTiers"/>); ничего не подошло — null,
    /// вызывающий берёт модель сессии. Решение R0.5c — docs/decisions.md.
    /// </summary>
    public static string? PickModel(AccountProvider provider, IReadOnlyList<ProviderModel> models)
    {
        var ids = models.Select(m => m.Id).ToArray();
        return provider switch
        {
            AccountProvider.Anthropic => ids.Where(id => id.Contains("haiku", StringComparison.OrdinalIgnoreCase)).OrderBy(id => id, StringComparer.Ordinal).LastOrDefault(),
            AccountProvider.Zai => ids.FirstOrDefault(id => id.StartsWith("glm-4.5-air", StringComparison.OrdinalIgnoreCase))
                ?? ids.FirstOrDefault(id => !ZaiSkippedTiers.Any(tier => id.Contains(tier, StringComparison.OrdinalIgnoreCase))),
            _ => null,
        };
    }
}
