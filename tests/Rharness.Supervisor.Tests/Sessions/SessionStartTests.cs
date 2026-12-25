using System.ComponentModel;
using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Старт сессии: проверки спеки → ошибки раздела 6 (процесс не запускается); провал запуска; лимит; успешный старт и спека.</summary>
public class SessionStartTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static async Task<RpcException> ErrorOf(Task task)
    {
        try
        {
            await task;
        }
        catch (RpcException e)
        {
            return e;
        }

        throw new InvalidOperationException("ожидалась RpcException");
    }

    [Fact]
    public async Task ХарнесНеУстановлен_HarnessNotInstalled_АдаптерНеСоздавался()
    {
        var setup = new SessionsTestSetup();
        setup.UninstallClaude();

        var error = await ErrorOf(setup.Manager.StartAsync(setup.StartParams(), Ct));

        Assert.Equal((int)RpcErrorCode.HarnessNotInstalled, error.Error.Code);
        Assert.Contains("\"harness\":\"claude\"", error.Error.Data!.Value.GetRawText());
        Assert.False(setup.Created.Reader.TryRead(out _));
    }

    [Fact]
    public async Task АккаунтНеНайден_AccountNotFound()
    {
        var setup = new SessionsTestSetup();
        var parms = setup.StartParams() with { AccountId = "claude:nope" };

        var error = await ErrorOf(setup.Manager.StartAsync(parms, Ct));

        Assert.Equal((int)RpcErrorCode.AccountNotFound, error.Error.Code);
        Assert.Contains("\"accountId\":\"claude:nope\"", error.Error.Data!.Value.GetRawText());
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

        var error = await ErrorOf(setup.Manager.StartAsync(setup.StartParams(), Ct));

        Assert.Equal((int)RpcErrorCode.AccountInvalid, error.Error.Code);
        var data = error.Error.Data!.Value.GetRawText();
        Assert.Contains("\"status\":\"invalid\"", data);
        Assert.Contains("\"detail\":\"Ключ отклонён (HTTP 401).\"", data);
    }

    [Fact]
    public async Task ПапкиПроектаНет_ProjectNotFound()
    {
        var setup = new SessionsTestSetup();
        var parms = setup.StartParams() with { ProjectPath = @"C:\nope" };

        var error = await ErrorOf(setup.Manager.StartAsync(parms, Ct));

        Assert.Equal((int)RpcErrorCode.ProjectNotFound, error.Error.Code);
        Assert.Contains("\"projectPath\":\"C:\\\\nope\"", error.Error.Data!.Value.GetRawText());
    }

    [Theory]
    [InlineData("worktree")]
    [InlineData("branch")]
    public async Task ВеткаИлиWorktree_NotSupported_ДоВсехПроверок(string feature)
    {
        var setup = new SessionsTestSetup();
        setup.UninstallClaude();
        var parms = setup.StartParams(worktree: feature == "worktree" ? "wt-1" : null, branch: feature == "branch" ? "dev" : null);

        var error = await ErrorOf(setup.Manager.StartAsync(parms, Ct));

        Assert.Equal((int)RpcErrorCode.NotSupported, error.Error.Code);
        Assert.Contains($"\"feature\":\"{feature}\"", error.Error.Data!.Value.GetRawText());
    }

    [Fact]
    public async Task InitНеПришёл_HandshakeTimeout_ПроцессУбит_СессияНеОпубликована()
    {
        var setup = new SessionsTestSetup(options: SessionsTestSetup.TestOptions with { InitTimeout = TimeSpan.FromMilliseconds(200) });
        var (adapter, start) = await setup.StartPending(Ct);

        var error = await ErrorOf(start);

        Assert.Equal((int)RpcErrorCode.HandshakeTimeout, error.Error.Code);
        Assert.Contains("\"timeoutMs\":200", error.Error.Data!.Value.GetRawText());
        Assert.True(adapter.Disposed);
        Assert.Empty(setup.Manager.List());
        Assert.DoesNotContain(setup.Frames(), f => f.Method == Methods.SessionEvent);
    }

    [Fact]
    public async Task ПроцессУмерДоInit_HarnessStartFailed_КодИХвостStderr()
    {
        var setup = new SessionsTestSetup();
        var (adapter, start) = await setup.StartPending(Ct);
        adapter.Die(3, "Error: boom");

        var error = await ErrorOf(start);

        Assert.Equal((int)RpcErrorCode.HarnessStartFailed, error.Error.Code);
        var data = error.Error.Data!.Value.GetRawText();
        Assert.Contains("\"exitCode\":3", data);
        Assert.Contains("\"stderrTail\":\"Error: boom\"", data);
        Assert.Empty(setup.Manager.List());
    }

    [Fact]
    public async Task ЗапускУпал_HarnessStartFailed_СТекстомИсключения()
    {
        var setup = new SessionsTestSetup(adapterFactory: () => new FakeHarnessAdapter { ThrowOnStart = new Win32Exception("The system cannot find the file specified") });

        var error = await ErrorOf(setup.Manager.StartAsync(setup.StartParams(), Ct));

        Assert.Equal((int)RpcErrorCode.HarnessStartFailed, error.Error.Code);
        Assert.Contains("cannot find the file", error.Error.Data!.Value.GetRawText());
        Assert.DoesNotContain("\"exitCode\"", error.Error.Data!.Value.GetRawText());
    }

    [Fact]
    public async Task ЛимитСессий_SupervisorBusy_ОсвобождаетсяЗакрытием()
    {
        var setup = new SessionsTestSetup();
        await setup.StartAsync(ct: Ct);
        await setup.StartAsync(ct: Ct);

        var error = await ErrorOf(setup.Manager.StartAsync(setup.StartParams(), Ct));

        Assert.Equal((int)RpcErrorCode.SupervisorBusy, error.Error.Code);
        Assert.Contains("\"operation\":\"session/start\"", error.Error.Data!.Value.GetRawText());

        var first = setup.Manager.List()[0].SessionId;
        await setup.Manager.CloseAsync(new SessionCloseParams(first), Ct);
        var (_, third) = await setup.StartAsync(ct: Ct);
        Assert.NotEqual(first, third.SessionId);
    }

    [Fact]
    public async Task УспешныйСтарт_РезультатПоInit_СпекаЗапуска_СессияВСписке()
    {
        var setup = new SessionsTestSetup();
        setup.Accounts.Materialized["ANTHROPIC_API_KEY"] = null;
        setup.Environment.Values["PATH"] = @"C:\Windows";
        var parms = setup.StartParams(prompt: "Привет") with { Model = "glm-x", PermissionMode = PermissionMode.Plan };
        var start = setup.Manager.StartAsync(parms, Ct);
        var created = await setup.Created.Reader.ReadAsync(Ct);
        created.Initialize("glm-sonnet", PermissionMode.AcceptEdits, @"C:\work\app");

        var result = await start;

        Assert.StartsWith("s_", result.SessionId);
        Assert.Equal("glm-sonnet", result.Model);
        Assert.Equal(@"C:\work\app", result.Cwd);
        Assert.Equal(PermissionMode.AcceptEdits, result.PermissionMode);
        Assert.Equal(created.Capabilities.Names(), result.Capabilities);

        var spec = created.Spec!;
        var cliJs = HarnessLaunch.CliJs(setup.Locator.Locate(HarnessCatalog.ClaudeCode)!, HarnessCatalog.ClaudeCode);
        Assert.Equal(SessionsTestSetup.NodeExecutable, spec.ExePath);
        Assert.Equal(new[] { cliJs, "--setting-sources", "project" }, spec.Arguments);
        Assert.Equal(@"C:\work\app", spec.WorkingDirectory);
        Assert.Equal("Привет", spec.Prompt);
        Assert.Equal("glm-x", spec.Model);
        Assert.Equal(PermissionMode.Plan, spec.PermissionMode);
        Assert.Equal("1", spec.Environment["DISABLE_AUTOUPDATER"]);
        Assert.Equal(Path.GetDirectoryName(SessionsTestSetup.NodeExecutable) + ";" + @"C:\Windows", spec.Environment["PATH"]);
        Assert.Null(spec.Environment["ANTHROPIC_API_KEY"]); // материализация OAuth убирает env-ключи: ключ в спеке с null
        Assert.Equal(new[] { SessionsTestSetup.OAuthAccountId }, setup.Accounts.MaterializedFor.Select(a => a.Id).ToArray());

        var session = Assert.Single(setup.Manager.List());
        Assert.Equal(SessionPhase.Running, session.Phase); // промпт ушёл — первый ход идёт
        Assert.Equal(4242, session.Pid);
        Assert.Equal("glm-sonnet", session.Model);
        Assert.Equal(new[] { Kinds.ProcessState }, (await setup.WaitForEventsAsync(1, Ct)).Select(e => e.Kind).ToArray());
    }

    [Fact]
    public async Task СтартБезПромпта_Idle()
    {
        var setup = new SessionsTestSetup();
        var (_, result) = await setup.StartAsync(ct: Ct);

        var session = Assert.Single(setup.Manager.List());
        Assert.Equal(SessionPhase.Idle, session.Phase);
        Assert.Equal(SessionState.Idle, session.State);
        Assert.Equal(result.SessionId, session.SessionId);
    }

    [Fact]
    public async Task ЯвныйExe_ВместоИзолированнойУстановки()
    {
        var setup = new SessionsTestSetup(launchOverride: new HarnessLaunch(@"C:\tools\claude.exe", []));
        setup.UninstallClaude();

        var (adapter, _) = await setup.StartAsync(ct: Ct);

        Assert.Equal(@"C:\tools\claude.exe", adapter.Spec!.ExePath);
        Assert.Equal(new[] { "--setting-sources", "project" }, adapter.Spec.Arguments);
        Assert.False(adapter.Spec.Environment.ContainsKey("PATH"));
    }
}
