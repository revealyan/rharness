using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Методы <c>accounts/*</c> (docs/protocol.md, раздел 3): аккаунты, которыми запускается харнес.
/// Пока супервизор отвечает NOT_SUPPORTED (-32014) — пробрасывается как <see cref="RpcException"/>.
/// </summary>
public sealed class AccountsApi(RpcConnection connection)
{
    /// <summary>Читает родной конфиг и env сейчас; пусто = «не залогинен → Войти». Ошибки: HARNESS_UNKNOWN.</summary>
    public Task<AccountsResult> DetectAsync(string harness, CancellationToken ct = default) =>
        connection.CallAsync<AccountsResult>(Methods.AccountsDetect, new AccountsDetectParams(harness).ToJson(), ct);

    /// <summary>Что супервизор знает сейчас (кэш; пусто, пока не вызван detect).</summary>
    public Task<AccountsResult> ListAsync(CancellationToken ct = default) =>
        connection.CallAsync<AccountsResult>(Methods.AccountsList, ct);

    /// <summary>Микрозапрос; обновляет кэш статусов. Ошибки: ACCOUNT_NOT_FOUND, HARNESS_NOT_INSTALLED.</summary>
    public Task<AccountsValidateResult> ValidateAsync(string accountId, CancellationToken ct = default) =>
        connection.CallAsync<AccountsValidateResult>(Methods.AccountsValidate, new AccountsValidateParams(accountId).ToJson(), ct);

    /// <summary>Открывает родной логин в отдельном терминале; окончание — <see cref="SupervisorClient.LoginFinished"/>.</summary>
    public Task<AccountsLoginResult> LoginAsync(string harness, CancellationToken ct = default) =>
        connection.CallAsync<AccountsLoginResult>(Methods.AccountsLogin, new AccountsLoginParams(harness).ToJson(), ct);
}
