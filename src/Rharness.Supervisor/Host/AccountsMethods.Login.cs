using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;
using WireLoginOutcome = Rharness.Protocol.LoginOutcome;

namespace Rharness.Supervisor.Host;

/// <summary>
/// <c>accounts/login</c> — родной вход в отдельном терминале: отвечает <c>loginId</c> сразу, окно открывается в фоновой
/// задаче («один логин за раз» → <c>SUPERVISOR_BUSY</c>), окончание — уведомлением <c>accounts/loginFinished</c>.
/// </summary>
public sealed partial class AccountsMethods
{
    /// <summary>Имя операции в <c>SUPERVISOR_BUSY</c> — как метод.</summary>
    public const string LoginOperation = Methods.AccountsLogin;

    private readonly SemaphoreSlim _loginGate = new(1, 1);
    private Task? _login;

    /// <summary>Отвечает сразу; окно родного входа открывается в фоновой задаче — окончание уведомлением.</summary>
    public Task<AccountsLoginResult> LoginAsync(AccountsLoginParams parms, CancellationToken ct)
    {
        var harness = RequireNativeHarness(parms.Harness);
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
}
