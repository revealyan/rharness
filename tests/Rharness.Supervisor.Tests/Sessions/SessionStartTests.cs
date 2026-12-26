using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Старт сессии: лимит параллельных, успешный старт (результат по init, спека запуска, список), явный exe.</summary>
public class SessionStartTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task ЛимитСессий_SupervisorBusy_ОсвобождаетсяЗакрытием()
    {
        var setup = new SessionsTestSetup();
        await setup.StartAsync(ct: Ct);
        await setup.StartAsync(ct: Ct);

        var error = await SessionAssert.ErrorOf(setup.Manager.StartAsync(setup.StartParams(), Ct));

        Assert.Equal((int)RpcErrorCode.SupervisorBusy, error.Code);
        Assert.Contains("\"operation\":\"session/start\"", error.Data!.Value.GetRawText());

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
        Assert.Equal("glm-sonnet", session.Model);
        // PID приходит с событием processState, которое насос подаёт асинхронно после ответа session/start, а List() отдаёт
        // снимок на момент вызова: ждём событие (насос применяет его к сессии до отправки в канал) и перечитываем снимок
        Assert.Equal(new[] { Kinds.UserMessage, Kinds.ProcessState }, (await setup.WaitForEventsAsync(2, Ct)).Select(e => e.Kind).ToArray());
        Assert.Equal(4242, Assert.Single(setup.Manager.List()).Pid);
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
