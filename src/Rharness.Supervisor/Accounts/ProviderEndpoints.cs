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
}
