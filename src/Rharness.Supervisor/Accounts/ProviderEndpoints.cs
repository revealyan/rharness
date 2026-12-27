namespace Rharness.Supervisor.Accounts;

/// <summary>Модель провайдера одной строкой: id — как его понимает API (уходит в <c>session/start.model</c>), имя — если дали.</summary>
public sealed record ProviderModel(string Id, string? DisplayName);

/// <summary>Куда и как ходить к провайдеру: base URL, путь списка моделей, семейство Anthropic (нужен <c>anthropic-version</c>), схема авторизации.</summary>
public sealed record ProviderEndpoint(AccountProvider Provider, string BaseUrl, string ModelsPath, bool AnthropicFamily, bool Bearer);

/// <summary>
/// Стандартные адреса провайдеров (ответ владельца 9) и то, чем они различаются на проводе. Авторизация — та же,
/// с какой харнес обратится к провайдеру после материализации: anthropic — <c>x-api-key</c>, zai и openai — Bearer.
/// ? решение дочки: проверка и список моделей идут с этой же схемой — иначе «рабочий» не гарантировал бы запуск.
/// </summary>
public static class ProviderEndpoints
{
    public const string AnthropicBaseUrl = "https://api.anthropic.com";

    public const string ZaiBaseUrl = "https://api.z.ai/api/anthropic";

    public const string OpenAiBaseUrl = "https://api.openai.com/v1";

    /// <summary>Семейство Anthropic: <c>{base}/v1/models</c>; OpenAI — <c>{base}/models</c>.</summary>
    public const string AnthropicModelsPath = "/v1/models";

    public const string OpenAiModelsPath = "/models";

    public static string DefaultBaseUrl(AccountProvider provider) => provider switch
    {
        AccountProvider.Anthropic => AnthropicBaseUrl,
        AccountProvider.Zai => ZaiBaseUrl,
        AccountProvider.Openai => OpenAiBaseUrl,
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, "Неизвестный провайдер."),
    };

    /// <summary>Свой base URL аккаунта (без хвостового <c>/</c>) или стандартный — провайдеру.</summary>
    public static string EffectiveBaseUrl(AccountProvider provider, string? baseUrl) =>
        string.IsNullOrWhiteSpace(baseUrl) ? DefaultBaseUrl(provider) : baseUrl.Trim().TrimEnd('/');

    public static ProviderEndpoint For(AccountProvider provider, string baseUrl) => provider switch
    {
        AccountProvider.Anthropic => new(provider, baseUrl, AnthropicModelsPath, AnthropicFamily: true, Bearer: false),
        AccountProvider.Zai => new(provider, baseUrl, AnthropicModelsPath, AnthropicFamily: true, Bearer: true),
        AccountProvider.Openai => new(provider, baseUrl, OpenAiModelsPath, AnthropicFamily: false, Bearer: true),
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, "Неизвестный провайдер."),
    };

    /// <summary>Почему HTTP-проверка не удалась — человекочитаемо, без секрета (его в исключениях и так нет).</summary>
    internal static string Reason(Exception ex, TimeSpan timeout) => ex switch
    {
        TaskCanceledException => $"Нет ответа за {timeout.TotalSeconds:N0} с.",
        HttpRequestException http => "Нет связи с сервером: " + (http.InnerException?.Message ?? http.Message),
        UriFormatException => "Base URL задан некорректно.",
        FormatException => "В ключе недопустимые символы.",
        _ => $"{ex.GetType().Name}: {ex.Message}",
    };

    /// <summary>
    /// Эндпоинт списка моделей для аккаунта харнеса: тот же <see cref="For"/>, но с проверкой матрицы
    /// <see cref="HarnessProviders"/> — иначе NOT_SUPPORTED <c>{harness}:{provider}</c>. Для Codex список моделей
    /// берётся с того же адреса провайдера, что и у Claude: id моделей у Z.ai одинаковы для Anthropic- и Responses-
    /// протоколов, а <c>/v1/models</c> на Anthropic-адресе проверен живьём (R0.8a).
    /// </summary>
    public static ProviderEndpoint ForHarness(string harness, AccountProvider provider, string baseUrl)
    {
        if (!HarnessProviders.IsSupported(harness, provider))
        {
            throw new UnsupportedHarnessProviderException(harness, provider);
        }

        return For(provider, EffectiveBaseUrl(provider, baseUrl));
    }
}

/// <summary>Харнес не говорит с провайдером (Codex ← Anthropic — ждёт авторутинга, ответ 9).</summary>
public sealed class UnsupportedHarnessProviderException(string harness, AccountProvider provider)
    : Exception($"{harness} не работает с провайдером {provider}")
{
    /// <summary>Значение <c>feature</c> для NOT_SUPPORTED.</summary>
    public string Feature => HarnessProviders.Feature(harness, provider);
}

/// <summary>
/// Матрица «харнес × провайдер» (ответ 9: один аккаунт кормит несколько харнесов): какие провайдеры харнес понимает
/// нативно. Claude Code: все три (anthropic → x-api-key, zai/openai → Bearer через ANTHROPIC_BASE_URL).
/// Codex: openai (встроенный провайдер) и zai (кастомный, Responses-эндпоинт); anthropic — только через авторутинг
/// (R0.11, развилка владельца) → NOT_SUPPORTED <c>codex:anthropic</c>.
/// </summary>
public static class HarnessProviders
{
    public static bool IsSupported(string harness, AccountProvider provider) => harness.ToLowerInvariant() switch
    {
        "claude" => true,
        "codex" => provider is AccountProvider.Openai or AccountProvider.Zai,
        _ => false,
    };

    public static string Feature(string harness, AccountProvider provider) =>
        harness.ToLowerInvariant() + ":" + provider.ToString().ToLowerInvariant();
}
