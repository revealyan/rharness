using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using CoreStatus = Rharness.Supervisor.Accounts.AccountStatus;
using CoreProvider = Rharness.Supervisor.Accounts.AccountProvider;
using CoreKind = Rharness.Supervisor.Accounts.AccountKind;
using CoreSource = Rharness.Supervisor.Accounts.AccountSource;
using CoreAccount = Rharness.Supervisor.Accounts.AccountInfo;

namespace Rharness.Supervisor.Host;

/// <summary>
/// R0.8a: <c>accounts/validate</c> и <c>accounts/models</c> для именованных аккаунтов. Проверка — HTTP к провайдеру
/// тем же способом, каким харнес станет звать API (ProviderEndpoints), статус и пояснение — в метаданные. Модели —
/// с кэшем 10 минут; неудача списка — тоже проверка (401/403 — протух, остальное — ошибка). Native-ключ из env
/// list-ается тоже (адрес и схема — из переменных окружения); native OAuth — NOT_SUPPORTED: ключа у нас нет.
/// </summary>
public sealed partial class AccountsMethods
{
    public Task<AccountsValidateResult> ValidateStoredAsync(AccountRecord record, CancellationToken ct) => record.Kind == CoreKind.ApiKey
        ? ValidateKeyAsync(record, ct)
        : ValidateStoredNativeAsync(record, ct);

    /// <summary>Родной конфиг под именем проверяется как OAuth: установленным харнесом (<c>claude auth status</c>).</summary>
    private async Task<AccountsValidateResult> ValidateStoredNativeAsync(AccountRecord record, CancellationToken ct)
    {
        var harness = RequireHarness(record.Harness);
        if (locator.Locate(harness) is null)
        {
            throw ResourceErrors.HarnessNotInstalled(harness.Name);
        }

        return Remember(record, await provider.ValidateAsync(
            new CoreAccount(record.Id, record.Harness, record.Name, CoreKind.Native, CoreSource.Config), ct));
    }

    private async Task<AccountsValidateResult> ValidateKeyAsync(AccountRecord record, CancellationToken ct)
    {
        var secret = keyAccounts.Secrets.Get(record.Id);
        var validation = secret is null
            ? new AccountValidation(CoreStatus.Invalid, "Ключ не найден — создайте аккаунт заново.", DateTimeOffset.UtcNow)
            : await keyAccounts.Providers.ValidateAsync(ProviderEndpoints.For(RequireProvider(record), ProviderEndpoints.EffectiveBaseUrl(RequireProvider(record), record.BaseUrl)), secret, ct);
        return Remember(record, validation);
    }

    public async Task<AccountsModelsResult> ModelsAsync(AccountsModelsParams parms, CancellationToken ct)
    {
        var accountId = ResourceErrors.Require(parms.AccountId, "accountId");
        if (keyAccounts.Store.Find(accountId) is { } stored && stored.Kind == CoreKind.ApiKey)
        {
            var provider = RequireProvider(stored);
            return await ModelsOfAsync(stored, accountId, ProviderEndpoints.For(provider, ProviderEndpoints.EffectiveBaseUrl(provider, stored.BaseUrl)),
                keyAccounts.Secrets.Get(accountId), parms.Refresh, ct);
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

    /// <summary>
    /// Статус и пояснение — в метаданные. Аккаунт могли удалить, пока шёл запрос к провайдеру (ответы канала не
    /// упорядочены: delete и models одного аккаунта идут параллельно) — тогда писать некуда, итог просто возвращаем.
    /// </summary>
    private AccountsValidateResult Remember(AccountRecord record, AccountValidation validation)
    {
        try
        {
            keyAccounts.Store.Update(record with
            {
                Status = validation.Status,
                LastValidatedAt = validation.CheckedAt.UtcDateTime,
                LastError = validation.Status is CoreStatus.Invalid or CoreStatus.Error ? validation.Detail : null,
            });
        }
        catch (KeyNotFoundException)
        {
            // аккаунт удалён во время проверки
        }

        return new AccountsValidateResult((Protocol.AccountStatus)validation.Status, validation.Detail, validation.CheckedAt.UtcDateTime);
    }

    private static CoreProvider RequireProvider(AccountRecord record) =>
        record.Provider is { } provider ? provider : throw new RpcException(HostErrors.InternalError("У аккаунта не задан провайдер."));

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
