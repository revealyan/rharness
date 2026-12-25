using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;
using WireLoginOutcome = Rharness.Protocol.LoginOutcome;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Привязка <c>accounts/*</c> к блоку Accounts (docs/protocol.md, раздел 3). Detect читает родной конфиг сейчас и
/// заполняет <see cref="AccountCache"/>; list отдаёт кэш + именованные аккаунты из <see cref="AccountStore"/>;
/// validate — native (микрозапрос по accountId из кэша) или именованный (HTTP к провайдеру, AccountsMethods.Models.cs);
/// login — долгий: отвечает <c>loginId</c> сразу, родной вход идёт в фоновой задаче («один логин за раз» →
/// <c>SUPERVISOR_BUSY</c>), итог — уведомлением <c>accounts/loginFinished</c>. Именованные аккаунты (create / update /
/// delete / models) и база харнесов — в AccountsMethods.Stored.cs и AccountsMethods.Models.cs.
/// </summary>
public sealed partial class AccountsMethods(
    IAccountProvider provider,
    HarnessCatalog catalog,
    HarnessLocator locator,
    AccountCache cache,
    OutboundCalls outbound,
    KeyAccounts keyAccounts,
    IEnvironmentProvider environment) : IAsyncDisposable
{
    /// <summary>Имя операции в <c>SUPERVISOR_BUSY</c> — как метод.</summary>
    public const string LoginOperation = Methods.AccountsLogin;

    private readonly SemaphoreSlim _loginGate = new(1, 1);
    private readonly CancellationTokenSource _shutdown = new();
    private Task? _login;

    /// <summary>Родные конфиги сейчас + именованные аккаунты из магазина.</summary>
    public async Task<AccountsResult> DetectAsync(AccountsDetectParams parms, CancellationToken ct)
    {
        var harness = RequireHarness(parms.Harness);
        cache.Remember(harness.Name, await provider.DetectAsync(ct), keepStatus: true);
        return await ListAsync(new AccountsListParams(), ct);
    }

    /// <summary>
    /// Что супервизор знает сейчас: native — кэш (пустой — читаем родные конфиги сами: у человека, который ещё не
    /// открывал настройки, аккаунт уже есть, и оболочка с первого кадра видит реальное состояние; ошибка чтения — не
    /// повод ломать list, явный detect покажет её текстом), именованные — accounts.json.
    /// </summary>
    public async Task<AccountsResult> ListAsync(AccountsListParams parms, CancellationToken ct)
    {
        await EnsureNativeCachedAsync(ct);
        return new AccountsResult([.. cache.List(), .. keyAccounts.Store.List().Select(ToWire)]);
    }

    public async Task<AccountsValidateResult> ValidateAsync(AccountsValidateParams parms, CancellationToken ct)
    {
        var accountId = ResourceErrors.Require(parms.AccountId, "accountId");
        if (keyAccounts.Store.Find(accountId) is { } stored)
        {
            return await ValidateStoredAsync(stored, ct);
        }

        var cached = cache.Find(accountId) ?? throw ResourceErrors.AccountNotFound(accountId);
        var harness = RequireHarness(cached.Account.Harness);

        // микрозапрос идёт установленным харнесом (auth status) — без него проверять нечем
        if (locator.Locate(harness) is null)
        {
            throw ResourceErrors.HarnessNotInstalled(harness.Name);
        }

        var validation = await provider.ValidateAsync(cached.Account, ct);
        cache.Update(accountId, validation);
        return new AccountsValidateResult((Protocol.AccountStatus)validation.Status, validation.Detail, validation.CheckedAt.UtcDateTime);
    }

    private async Task EnsureNativeCachedAsync(CancellationToken ct)
    {
        if (!cache.List().Any())
        {
            foreach (var harness in catalog.All.Where(candidate => string.Equals(provider.Harness, candidate.Name, StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    cache.Remember(harness.Name, await provider.DetectAsync(ct), keepStatus: true);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // родной конфиг не прочитался — список останется пустым
                }
            }
        }
    }

    /// <summary>Отвечает сразу; окно родного входа открывается в фоновой задаче — окончание уведомлением.</summary>
    public Task<AccountsLoginResult> LoginAsync(AccountsLoginParams parms, CancellationToken ct)
    {
        var harness = RequireHarness(parms.Harness);
        if (locator.Locate(harness) is null)
        {
            throw ResourceErrors.HarnessNotInstalled(harness.Name);
        }

        if (!_loginGate.Wait(0))
        {
            throw ResourceErrors.SupervisorBusy(LoginOperation);
        }

        var loginId = "l_" + Guid.NewGuid().ToString("N")[..12];
        _login = Task.Run(() => LoginInBackgroundAsync(loginId, harness));
        return Task.FromResult(new AccountsLoginResult(loginId));
    }

    /// <summary>
    /// Родной вход: человек сам закрывает окно; после входа — detect заново (статусы сбрасываем: ключи могли смениться)
    /// и уведомление. Ошибка канала при уведомлении не важна — отвечать уже некому.
    /// </summary>
    private async Task LoginInBackgroundAsync(string loginId, HarnessDefinition harness)
    {
        WireLoginOutcome outcome;
        string? accountId = null, detail = null;
        try
        {
            var result = await provider.LoginAsync(_shutdown.Token);
            (outcome, accountId, detail) = ((WireLoginOutcome)result.Outcome, result.Account?.Id, result.Detail);
            if (result.Account is { })
            {
                cache.Remember(harness.Name, await provider.DetectAsync(CancellationToken.None), keepStatus: false);
            }
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
        {
            return;
        }
        catch (Exception e)
        {
            (outcome, detail) = (WireLoginOutcome.Failed, e.Message);
        }
        finally
        {
            _loginGate.Release();
        }

        try
        {
            await outbound.NotifyLoginFinishedAsync(new(loginId, harness.Name, outcome, accountId, detail), CancellationToken.None);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // канал закрыт — уведомление некому доставить
        }
    }

    /// <summary>Харнес из каталога, у которого есть провайдер аккаунтов; в сборке 1 — claude.</summary>
    private HarnessDefinition RequireHarness(string? name)
    {
        var harness = catalog.Find(ResourceErrors.Require(name, "harness")) ?? throw ResourceErrors.HarnessUnknown(name!);
        if (!string.Equals(provider.Harness, harness.Name, StringComparison.OrdinalIgnoreCase))
        {
            throw ResourceErrors.NotSupported("accounts:" + harness.Name);
        }

        return harness;
    }

    /// <summary>Конец работы супервизора: окно входа закрывается (процесс убит по отмене), фоновая задача дождана.</summary>
    public async ValueTask DisposeAsync()
    {
        _shutdown.Cancel();
        if (_login is { } login)
        {
            try
            {
                await login;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // окно не убилось — супервизор всё равно выходит
            }
        }

        _shutdown.Dispose();
    }
}
