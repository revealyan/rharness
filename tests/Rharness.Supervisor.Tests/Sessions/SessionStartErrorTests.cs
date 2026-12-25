using System.ComponentModel;
using Rharness.Protocol;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Старт сессии: ошибки раздела 6 до запуска процесса, провал запуска (не запустился, умер до init, init не пришёл).</summary>
public class SessionStartErrorTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task ХарнесНеУстановлен_HarnessNotInstalled_АдаптерНеСоздавался()
    {
        var setup = new SessionsTestSetup();
        setup.UninstallClaude();

        var error = await SessionAssert.ErrorOf(setup.Manager.StartAsync(setup.StartParams(), Ct));

        Assert.Equal((int)RpcErrorCode.HarnessNotInstalled, error.Code);
        Assert.Contains("\"harness\":\"claude\"", error.Data!.Value.GetRawText());
        Assert.False(setup.Created.Reader.TryRead(out _));
    }

    [Fact]
    public async Task АккаунтНеНайден_AccountNotFound()
    {
        var setup = new SessionsTestSetup();
        var parms = setup.StartParams() with { AccountId = "claude:nope" };

        var error = await SessionAssert.ErrorOf(setup.Manager.StartAsync(parms, Ct));

        Assert.Equal((int)RpcErrorCode.AccountNotFound, error.Code);
        Assert.Contains("\"accountId\":\"claude:nope\"", error.Data!.Value.GetRawText());
    }

    [Fact]
    public async Task АккаунтПротух_AccountInvalid_СоСтатусомИПояснением()
    {
        var setup = new SessionsTestSetup();
        setup.Accounts.Accounts[0] = setup.Accounts.Accounts[0] with
        {
            Status = Rharness.Supervisor.Accounts.AccountStatus.Invalid,
            Detail = "Ключ отклонён (HTTP 401).",
        };

        var error = await SessionAssert.ErrorOf(setup.Manager.StartAsync(setup.StartParams(), Ct));

        Assert.Equal((int)RpcErrorCode.AccountInvalid, error.Code);
        var data = error.Data!.Value.GetRawText();
        Assert.Contains("\"status\":\"invalid\"", data);
        Assert.Contains("\"detail\":\"Ключ отклонён (HTTP 401).\"", data);
    }

    [Fact]
    public async Task ПапкиПроектаНет_ProjectNotFound()
    {
        var setup = new SessionsTestSetup();
        var parms = setup.StartParams() with { ProjectPath = @"C:\nope" };

        var error = await SessionAssert.ErrorOf(setup.Manager.StartAsync(parms, Ct));

        Assert.Equal((int)RpcErrorCode.ProjectNotFound, error.Code);
        Assert.Contains("\"projectPath\":\"C:\\\\nope\"", error.Data!.Value.GetRawText());
    }

    [Theory]
    [InlineData("worktree")]
    [InlineData("branch")]
    public async Task ВеткаИлиWorktree_NotSupported_ДоВсехПроверок(string feature)
    {
        var setup = new SessionsTestSetup();
        setup.UninstallClaude();
        var parms = setup.StartParams(worktree: feature == "worktree" ? "wt-1" : null, branch: feature == "branch" ? "dev" : null);

        var error = await SessionAssert.ErrorOf(setup.Manager.StartAsync(parms, Ct));

        Assert.Equal((int)RpcErrorCode.NotSupported, error.Code);
        Assert.Contains($"\"feature\":\"{feature}\"", error.Data!.Value.GetRawText());
    }

    [Fact]
    public async Task InitНеПришёл_HandshakeTimeout_ПроцессУбит_СессияНеОпубликована()
    {
        var setup = new SessionsTestSetup(options: SessionsTestSetup.TestOptions with { InitTimeout = TimeSpan.FromMilliseconds(200) });
        var (adapter, start) = await setup.StartPending(ct: Ct);

        var error = await SessionAssert.ErrorOf(start);

        Assert.Equal((int)RpcErrorCode.HandshakeTimeout, error.Code);
        Assert.Contains("\"timeoutMs\":200", error.Data!.Value.GetRawText());
        Assert.True(adapter.Disposed);
        Assert.Empty(setup.Manager.List());
        Assert.DoesNotContain(setup.Frames(), f => f.Method == Methods.SessionEvent);
    }

    [Fact]
    public async Task ПроцессУмерДоInit_HarnessStartFailed_КодИХвостStderr()
    {
        var setup = new SessionsTestSetup();
        var (adapter, start) = await setup.StartPending(ct: Ct);
        adapter.Die(3, "Error: boom");

        var error = await SessionAssert.ErrorOf(start);

        Assert.Equal((int)RpcErrorCode.HarnessStartFailed, error.Code);
        var data = error.Data!.Value.GetRawText();
        Assert.Contains("\"exitCode\":3", data);
        Assert.Contains("\"stderrTail\":\"Error: boom\"", data);
        Assert.Empty(setup.Manager.List());
    }

    [Fact]
    public async Task ЗапускУпал_HarnessStartFailed_СТекстомИсключения()
    {
        var setup = new SessionsTestSetup(adapterFactory: () => new FakeHarnessAdapter { ThrowOnStart = new Win32Exception("The system cannot find the file specified") });

        var error = await SessionAssert.ErrorOf(setup.Manager.StartAsync(setup.StartParams(), Ct));

        Assert.Equal((int)RpcErrorCode.HarnessStartFailed, error.Code);
        Assert.Contains("cannot find the file", error.Data!.Value.GetRawText());
        Assert.DoesNotContain("\"exitCode\"", error.Data!.Value.GetRawText());
    }

}
