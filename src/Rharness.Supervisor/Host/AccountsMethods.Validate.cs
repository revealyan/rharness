using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using CoreStatus = Rharness.Supervisor.Accounts.AccountStatus;
using CoreProvider = Rharness.Supervisor.Accounts.AccountProvider;
using CoreKind = Rharness.Supervisor.Accounts.AccountKind;
using CoreSource = Rharness.Supervisor.Accounts.AccountSource;
using CoreAccount = Rharness.Supervisor.Accounts.AccountInfo;

namespace Rharness.Supervisor.Host;

/// <summary>
/// R0.8a: <c>accounts/validate</c> для именованных аккаунтов — HTTP к провайдеру тем же способом, каким харнес станет
/// звать API (ProviderEndpoints); native под именем — как OAuth, установленным харнесом. Итог — в метаданные
/// (<see cref="Remember"/>), оттуда — в <c>accounts/list</c>. Список моделей — AccountsMethods.Models.cs.
/// </summary>
public sealed partial class AccountsMethods
{
    public Task<AccountsValidateResult> ValidateStoredAsync(AccountRecord record, CancellationToken ct) => record.Kind == CoreKind.ApiKey
        ? ValidateKeyAsync(record, ct)
        : ValidateStoredNativeAsync(record, ct);

    /// <summary>Родной конфиг под именем проверяется как OAuth: установленным харнесом (<c>claude auth status</c>).</summary>
    private async Task<AccountsValidateResult> ValidateStoredNativeAsync(AccountRecord record, CancellationToken ct)
    {
        var harness = RequireNativeHarness(record.Harness); // native Codex (~/.codex) — позже, пока accounts:codex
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
            : await keyAccounts.Providers.ValidateAsync(EndpointFor(record, RequireProvider(record)), secret, ct); // по харнесу аккаунта: матрица и адрес
        return Remember(record, validation);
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
}
