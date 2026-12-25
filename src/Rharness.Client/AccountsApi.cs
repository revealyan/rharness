using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Методы <c>accounts/*</c> (docs/protocol.md, раздел 3): аккаунты, которыми запускается харнес. R0.8a: именованные
/// аккаунты по ключу — <c>create | update | delete | models</c>; секрет уходит только в params create / update.
/// Пока супервизор отвечает NOT_SUPPORTED (-32014) — пробрасывается как <see cref="RpcException"/>.
/// </summary>
public sealed class AccountsApi(RpcConnection connection)
{
    /// <summary>Читает родной конфиг и env сейчас; пусто = «не залогинен → Войти». Ошибки: HARNESS_UNKNOWN.</summary>
    public Task<AccountsResult> DetectAsync(string harness, CancellationToken ct = default) =>
        connection.CallAsync<AccountsResult>(Methods.AccountsDetect, new AccountsDetectParams(harness).ToJson(), ct);

    /// <summary>Что супервизор знает сейчас: native (кэш) и именованные (accounts.json); пусто, пока не вызван detect.</summary>
    public Task<AccountsResult> ListAsync(CancellationToken ct = default) =>
        connection.CallAsync<AccountsResult>(Methods.AccountsList, ct);

    /// <summary>Микрозапрос (native — харнес, именованный — провайдеру); обновляет статус. Ошибки: ACCOUNT_NOT_FOUND, HARNESS_NOT_INSTALLED (native).</summary>
    public Task<AccountsValidateResult> ValidateAsync(string accountId, CancellationToken ct = default) =>
        connection.CallAsync<AccountsValidateResult>(Methods.AccountsValidate, new AccountsValidateParams(accountId).ToJson(), ct);

    /// <summary>Открывает родной логин в отдельном терминале; окончание — <see cref="SupervisorClient.LoginFinished"/>.</summary>
    public Task<AccountsLoginResult> LoginAsync(string harness, CancellationToken ct = default) =>
        connection.CallAsync<AccountsLoginResult>(Methods.AccountsLogin, new AccountsLoginParams(harness).ToJson(), ct);

    /// <summary>Именованный аккаунт (features 4.1, 4.9). Ошибки: INVALID_PARAMS (name / provider / apiKey / baseUrl), HARNESS_UNKNOWN.</summary>
    public Task<AccountResult> CreateAsync(AccountsCreateParams parms, CancellationToken ct = default) =>
        connection.CallAsync<AccountResult>(Methods.AccountsCreate, parms.ToJson(), ct);

    /// <summary>Переименовать, сменить base URL (пустая строка — стандартный), заменить ключ (features 4.13). Ошибки: ACCOUNT_NOT_FOUND, INVALID_PARAMS.</summary>
    public Task<AccountResult> UpdateAsync(AccountsUpdateParams parms, CancellationToken ct = default) =>
        connection.CallAsync<AccountResult>(Methods.AccountsUpdate, parms.ToJson(), ct);

    /// <summary>Удаляет метаданные и секрет; база харнеса, указывавшая на аккаунт, сбрасывается. Ошибки: ACCOUNT_NOT_FOUND.</summary>
    public Task<EmptyResult> DeleteAsync(string accountId, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.AccountsDelete, new AccountsDeleteParams(accountId).ToJson(), ct);

    /// <summary>Модели провайдера аккаунта (features 4.3): отсортированы, кэш 10 минут; <paramref name="refresh"/> — мимо кэша. Ошибки: ACCOUNT_NOT_FOUND, ACCOUNT_INVALID (401/403), NOT_SUPPORTED (native OAuth).</summary>
    public Task<AccountsModelsResult> ModelsAsync(string accountId, bool refresh = false, CancellationToken ct = default) =>
        connection.CallAsync<AccountsModelsResult>(Methods.AccountsModels, new AccountsModelsParams(accountId, refresh).ToJson(), ct);
}

/// <summary>База харнеса (features 4.6): <c>defaults/get | set</c> — аккаунт и модель, которые <c>session/start</c> берёт без явных полей.</summary>
public sealed class DefaultsApi(RpcConnection connection)
{
    /// <summary>База или null-поля. Ошибки: HARNESS_UNKNOWN.</summary>
    public Task<HarnessDefault> GetAsync(string harness, CancellationToken ct = default) =>
        connection.CallAsync<HarnessDefault>(Methods.DefaultsGet, new DefaultsGetParams(harness).ToJson(), ct);

    /// <summary>Задаёт базу: null — сбросить поле, оба null — убрать запись. Ошибки: ACCOUNT_NOT_FOUND, HARNESS_UNKNOWN.</summary>
    public Task<HarnessDefault> SetAsync(HarnessDefault defaults, CancellationToken ct = default) =>
        connection.CallAsync<HarnessDefault>(Methods.DefaultsSet, new DefaultsSetParams(defaults.Harness, defaults.AccountId, defaults.Model).ToJson(), ct);
}
