using System.Net;
using System.Net.Http.Headers;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Проверка аккаунтов Claude Code. Ключ: <c>GET {base}/v1/models</c> — 200 рабочий, 401/403 протух, остальное и
/// неполадки сети — «неизвестно» с причиной. OAuth: <c>claude auth status</c> установленным харнесом. Секрет только
/// в заголовке запроса — в сообщения не попадает по построению.
/// </summary>
public sealed partial class ClaudeAccountProvider : IAccountProvider
{
    public static readonly TimeSpan ValidationTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Без ANTHROPIC_BASE_URL; с ним (шлюз, прокси) спрашиваем шлюз — ключ выдан ему.</summary>
    public const string DefaultBaseUrl = "https://api.anthropic.com";

    public const string ModelsPath = "/v1/models";

    public const string AnthropicVersionHeader = "anthropic-version";

    public const string AnthropicVersion = "2023-06-01";

    public const string ApiKeyHeader = "x-api-key";

    public const string BearerScheme = "Bearer";

    private const int OkStatus = 200;
    private const int DetailLength = 300;

    public async Task<AccountValidation> ValidateAsync(AccountInfo account, CancellationToken cancellationToken = default)
    {
        if (account.Harness != HarnessId)
        {
            throw new ArgumentException($"Аккаунт {account.Id} принадлежит харнесу {account.Harness}, а не {HarnessId}.", nameof(account));
        }

        try
        {
            return account.Source == AccountSource.Env
                ? await ValidateApiKeyAsync(cancellationToken)
                : await ValidateOAuthAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Unknown(Reason(ex));
        }
    }

    private async Task<AccountValidation> ValidateApiKeyAsync(CancellationToken cancellationToken)
    {
        var key = FindApiKey();
        if (key is null)
        {
            return Unknown("Переменная окружения с ключом больше не задана.");
        }

        var baseUrl = environment.GetEnvironmentVariable(BaseUrlVariable);
        var requestUri = new Uri((string.IsNullOrWhiteSpace(baseUrl) ? DefaultBaseUrl : baseUrl.TrimEnd('/')) + ModelsPath);
        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        if (key.Value.Name == ApiKeyVariable)
        {
            request.Headers.Add(ApiKeyHeader, key.Value.Value);
        }
        else
        {
            request.Headers.Authorization = new AuthenticationHeaderValue(BearerScheme, key.Value.Value);
        }

        request.Headers.Add(AnthropicVersionHeader, AnthropicVersion);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ValidationTimeout);
        using var client = httpClientFactory();
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        return FromHttpStatus((int)response.StatusCode);
    }

    private async Task<AccountValidation> ValidateOAuthAsync(CancellationToken cancellationToken)
    {
        var install = currentInstall();
        if (install is null)
        {
            return Unknown("Claude Code не установлен — проверить вход нельзя.");
        }

        var request = new ProcessRequest(install.EntryPoint, ["auth", "status"], install.InstallDirectory, CliEnvironment(install), ValidationTimeout);
        var result = await runner.RunAsync(request, cancellationToken);
        if (result.TimedOut)
        {
            return Unknown($"claude auth status не завершился за {ValidationTimeout.TotalSeconds:N0} с.");
        }

        var now = DateTimeOffset.UtcNow;
        return ClaudeAuthStatus.Parse(result.StdOut, now)
            ?? Unknown("claude auth status ответил не JSON: " + Tail(result.CombinedOutput));
    }

    private AccountValidation FromHttpStatus(int status) => status switch
    {
        OkStatus => new AccountValidation(AccountStatus.Valid, $"HTTP {status}", DateTimeOffset.UtcNow),
        401 or 403 => new AccountValidation(AccountStatus.Invalid, $"Ключ отклонён (HTTP {status}).", DateTimeOffset.UtcNow),
        _ => Unknown($"Сервер ответил HTTP {status}."),
    };

    private static string Reason(Exception ex) => ex switch
    {
        TaskCanceledException => $"Нет ответа за {ValidationTimeout.TotalSeconds:N0} с.",
        HttpRequestException http => "Нет связи с сервером: " + (http.InnerException?.Message ?? http.Message),
        UriFormatException => $"{BaseUrlVariable} задаётся некорректно.",
        FormatException => "В ключе недопустимые символы.",
        _ => $"{ex.GetType().Name}: {ex.Message}",
    };

    private static AccountValidation Unknown(string detail) => new(AccountStatus.Unknown, Tail(detail), DateTimeOffset.UtcNow);

    private static string Tail(string text) => text.Length <= DetailLength ? text : text[..DetailLength] + "…";
}
