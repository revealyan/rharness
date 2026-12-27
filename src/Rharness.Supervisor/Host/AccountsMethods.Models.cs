using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using CoreStatus = Rharness.Supervisor.Accounts.AccountStatus;
using CoreProvider = Rharness.Supervisor.Accounts.AccountProvider;
using CoreKind = Rharness.Supervisor.Accounts.AccountKind;
using CoreSource = Rharness.Supervisor.Accounts.AccountSource;
using CoreAccount = Rharness.Supervisor.Accounts.AccountInfo;

namespace Rharness.Supervisor.Host;

/// <summary>
/// R0.8a: <c>accounts/models</c> — список моделей провайдера с кэшем 10 минут; неудача списка — тоже проверка
/// (401/403 — протух, остальное — ошибка; запись статуса — в AccountsMethods.Validate.cs). Native-ключ из env
/// list-ается тоже (адрес и схема — из переменных окружения); native OAuth — NOT_SUPPORTED: ключа у нас нет.
/// </summary>
public sealed partial class AccountsMethods
{
    public async Task<AccountsModelsResult> ModelsAsync(AccountsModelsParams parms, CancellationToken ct)
    {
        var accountId = ResourceErrors.Require(parms.AccountId, "accountId");
        if (keyAccounts.Store.Find(accountId) is { } stored && stored.Kind == CoreKind.ApiKey)
        {
            var provider = RequireProvider(stored);
            // матрица «харнес × провайдер» (Codex ← anthropic — NOT_SUPPORTED codex:anthropic); адрес — стандартный или свой аккаунта
            var endpoint = EndpointFor(stored, provider);
            return await ModelsOfAsync(stored, accountId, endpoint, keyAccounts.Secrets.Get(accountId), parms.Refresh, ct);
        }

        // native-ключ из env — тот же эндпоинт Anthropic; адрес из ANTHROPIC_BASE_URL, Bearer — если ключ в ANTHROPIC_AUTH_TOKEN
        if (cache.Find(accountId) is { } native && native.Account.Source == CoreSource.Env && FindEnvKey() is { } key)
        {
            var baseUrl = ProviderEndpoints.EffectiveBaseUrl(CoreProvider.Anthropic, environment.GetEnvironmentVariable(ClaudeAccountProvider.BaseUrlVariable));
            return await ModelsOfAsync(null, accountId, new ProviderEndpoint(CoreProvider.Anthropic, baseUrl, ProviderEndpoints.AnthropicModelsPath, AnthropicFamily: true, Bearer: key.Name == ClaudeAccountProvider.AuthTokenVariable),
                key.Value, parms.Refresh, ct);
        }

        throw ResourceErrors.NotSupported("accounts/models:" + accountId);
    }

    /// <summary>Кэш → провайдер → кэш; <paramref name="stored"/> — именованный аккаунт (статус обновляется), null — native-ключ.</summary>
    private async Task<AccountsModelsResult> ModelsOfAsync(
        AccountRecord? stored, string accountId, ProviderEndpoint endpoint, string? secret, bool refresh, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        if (!refresh && keyAccounts.Providers.TryGetCached(accountId, out var cached, out var fetchedAt))
        {
            return new AccountsModelsResult(accountId, cached.Select(ToWire).ToArray(), fetchedAt.UtcDateTime, FromCache: true);
        }

        if (secret is null)
        {
            const string missing = "Ключ не найден — создайте аккаунт заново.";
            throw Invalidated(stored, missing);
        }

        IReadOnlyList<ProviderModel> models;
        try
        {
            models = await keyAccounts.Providers.ListModelsAsync(endpoint, secret, ct);
        }
        catch (ProviderHttpException e)
        {
            throw Invalidated(stored, $"Сервер ответил HTTP {e.StatusCode}." + (e.BodyTail is { } tail && tail.Length > 0 ? " " + tail : string.Empty), e.StatusCode is 401 or 403);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            throw Failed(stored, ProviderEndpoints.Reason(e, ProviderClient.Timeout));
        }

        keyAccounts.Providers.Remember(accountId, models, now);
        if (stored is { })
        {
            Remember(stored, new AccountValidation(CoreStatus.Valid, "HTTP 200", now));
        }

        return new AccountsModelsResult(accountId, models.Select(ToWire).ToArray(), now.UtcDateTime, FromCache: false);
    }

    /// <summary>Статус и пояснение — в метаданные; <see cref="RpcException"/> для ответа (401/403 — ACCOUNT_INVALID, остальное — INTERNAL_ERROR).</summary>
    private RpcException Invalidated(AccountRecord? stored, string detail, bool rejected = true)
    {
        if (stored is { })
        {
            Remember(stored, new AccountValidation(rejected ? CoreStatus.Invalid : CoreStatus.Error, detail, DateTimeOffset.UtcNow));
        }

        return rejected
            ? ResourceErrors.AccountInvalid(stored?.Id ?? string.Empty, "invalid", detail)
            : new RpcException(HostErrors.InternalError(detail));
    }

    private RpcException Failed(AccountRecord? stored, string detail)
    {
        if (stored is { })
        {
            Remember(stored, new AccountValidation(CoreStatus.Error, detail, DateTimeOffset.UtcNow));
        }

        return new RpcException(HostErrors.InternalError(detail));
    }

    private static CoreProvider RequireProvider(AccountRecord record) =>
        record.Provider is { } provider ? provider : throw new RpcException(HostErrors.InternalError("У аккаунта не задан провайдер."));

    /// <summary>Эндпоинт по харнесу аккаунта; неподдерживаемая пара — NOT_SUPPORTED <c>{harness}:{provider}</c> (раздел 6).</summary>
    private static ProviderEndpoint EndpointFor(AccountRecord stored, CoreProvider provider)
    {
        try
        {
            return ProviderEndpoints.ForHarness(stored.Harness, provider, ProviderEndpoints.EffectiveBaseUrl(provider, stored.BaseUrl));
        }
        catch (UnsupportedHarnessProviderException e)
        {
            throw ResourceErrors.NotSupported(e.Feature);
        }
    }

    private static ModelInfo ToWire(ProviderModel model) => new(model.Id, model.DisplayName);

    /// <summary>Ключ из окружения — как его ищет ClaudeAccountProvider: ANTHROPIC_API_KEY, иначе ANTHROPIC_AUTH_TOKEN.</summary>
    private (string Name, string Value)? FindEnvKey()
    {
        foreach (var name in new[] { ClaudeAccountProvider.ApiKeyVariable, ClaudeAccountProvider.AuthTokenVariable })
        {
            if (environment.GetEnvironmentVariable(name) is { Length: > 0 } value)
            {
                return (name, value);
            }
        }

        return null;
    }
}
