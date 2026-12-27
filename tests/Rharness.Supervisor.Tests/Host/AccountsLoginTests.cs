using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Host;
using CoreOutcome = Rharness.Supervisor.Accounts.LoginOutcome;
using HarnessAccount = Rharness.Supervisor.Accounts.AccountInfo;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// accounts/login на фейках: loginId сразу (окно ещё открыто), второй логин → SUPERVISOR_BUSY, итог — уведомление
/// accounts/loginFinished (loggedIn с аккаунтом, cancelled без), после входа слот свободен и аккаунт в кэше.
/// </summary>
public class AccountsLoginTests
{
    private const string LoginClaude = """{"harness":"claude"}""";

    private static HarnessAccount OAuth => ResourcesTestSetup.OAuthAccount;

    [Fact]
    public async Task Login_LoginIdСразу_ВторойЛогинЗанят_ИтогУведомлением()
    {
        var setup = new ResourcesTestSetup();
        setup.InstallClaude();
        var window = new TaskCompletionSource<LoginResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        setup.Provider.OnLogin = _ => window.Task;
        var router = await setup.InitializedRouterAsync();

        var response = await router.CallAsync(2, Methods.AccountsLogin, LoginClaude);
        var loginId = response!.Result(ProtocolJson.Wire.AccountsLoginResult).LoginId;
        Assert.StartsWith("l_", loginId);
        Assert.Empty(setup.Frames());

        var busy = await router.CallAsync(3, Methods.AccountsLogin, LoginClaude);
        Assert.Equal((int)RpcErrorCode.SupervisorBusy, busy!.Error!.Code);
        Assert.Contains("\"operation\":\"accounts/login\"", busy.Error.Data!.Value.GetRawText());

        setup.Provider.Accounts.Add(OAuth);
        window.SetResult(new LoginResult(CoreOutcome.LoggedIn, OAuth, null));
        await setup.WaitUntilAsync(() => setup.Frames().Count == 1, TestContext.Current.CancellationToken);

        var finished = Assert.Single(setup.Notifications(Methods.AccountsLoginFinished, ProtocolJson.Wire.LoginFinishedNotification));
        Assert.Equal((loginId, "claude", Rharness.Protocol.LoginOutcome.LoggedIn, "claude:oauth", (string?)null),
            (finished.LoginId, finished.Harness, finished.Outcome, finished.AccountId, finished.Detail));
        Assert.Equal("claude:oauth", Assert.Single((await router.CallAsync(4, Methods.AccountsList))!.Result(ProtocolJson.Wire.AccountsResult).Accounts).Id);
        Assert.Null((await router.CallAsync(5, Methods.AccountsLogin, LoginClaude))!.Error);
    }

    [Fact]
    public async Task Login_ЗакрытоБезВхода_Cancelled()
    {
        var setup = new ResourcesTestSetup();
        setup.InstallClaude();
        setup.Provider.OnLogin = _ => Task.FromResult(new LoginResult(CoreOutcome.Cancelled, null, "Окно входа закрыто без входа."));
        var router = await setup.InitializedRouterAsync();

        await router.CallAsync(2, Methods.AccountsLogin, LoginClaude);
        await setup.WaitUntilAsync(() => setup.Frames().Count == 1, TestContext.Current.CancellationToken);

        var finished = Assert.Single(setup.Notifications(Methods.AccountsLoginFinished, ProtocolJson.Wire.LoginFinishedNotification));
        Assert.Equal(Rharness.Protocol.LoginOutcome.Cancelled, finished.Outcome);
        Assert.Null(finished.AccountId);
        Assert.Equal("Окно входа закрыто без входа.", finished.Detail);
    }

    [Theory]
    [InlineData("""{"harness":"gemini"}""", RpcErrorCode.HarnessUnknown)]
    [InlineData(LoginClaude, RpcErrorCode.HarnessNotInstalled)]
    public async Task Login_ОшибкиДоОткрытияОкна(string parms, RpcErrorCode code)
    {
        var router = await new ResourcesTestSetup().InitializedRouterAsync();

        var response = await router.CallAsync(2, Methods.AccountsLogin, parms);

        Assert.Equal((int)code, response!.Error!.Code);
    }
}
