using System.Text.Json;
using Rharness.Adapters;
using Rharness.Adapters.Codex;
using Rharness.Protocol;

namespace Rharness.Adapters.Codex.Tests;

/// <summary>
/// Рукопожатие app-server (АДР-007): командная строка <c>app-server</c>, initialize → initialized → thread/start
/// (resume → thread/resume) → init по ответу нити (модель, права, cwd, id нити); промпт спеки — первым ходом после ответа;
/// режимы прав → approvalPolicy + sandbox; смерть до ответа — HarnessStartException.
/// </summary>
public class CodexHandshakeTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Start_КоманднаяСтрокаИРукопожатиеИInitПоОтветуНити()
    {
        var (launcher, _, _, init) = await CodexTestRun.StartAsync(CodexTestRun.Spec(model: "gpt-5.4"), approvalPolicy: "onRequest", sandbox: "workspaceWrite");

        var start = launcher.Start!;
        Assert.Equal(@"C:\harness\node.exe", start.FileName);
        Assert.Equal([@"C:\harness\codex.js", "app-server"], start.Arguments);
        Assert.Equal(CodexTestRun.WorkingDirectory, start.WorkingDirectory);

        var frames = CodexTestRun.Frames(launcher.Server);
        Assert.Equal(["initialize", "initialized", "thread/start"], frames.Select(f => f.String("method")));
        var hello = frames[0];
        Assert.Equal(1, hello.GetProperty("id").GetInt64());
        Assert.Equal("rharness", hello.Get("params")!.Value.Get("clientInfo")!.Value.String("name"));
        Assert.Equal("0.3.1", hello.Get("params")!.Value.Get("clientInfo")!.Value.String("version"));
        var thread = frames[2].Get("params")!.Value;
        Assert.Equal(CodexTestRun.WorkingDirectory, thread.String("cwd"));
        Assert.Equal("gpt-5.4", thread.String("model"));
        Assert.Equal(("untrusted", "read-only"), (thread.String("approvalPolicy"), thread.String("sandbox"))); // в спеке режима нет → default → спрашивать всё; sandbox — kebab-case

        Assert.Equal("gpt-5.4", init.Model);
        Assert.Equal(CodexTestRun.ThreadId, init.HarnessSessionId);
        Assert.Equal(CodexTestRun.WorkingDirectory, init.Cwd);
        Assert.Equal(PermissionMode.AcceptEdits, init.PermissionMode); // onRequest + workspaceWrite
        Assert.Equal("0.180.0", init.Version);
        Assert.False(launcher.Server.HasExited);
    }

    [Fact]
    public async Task Init_ПраваИзОтветаНити_НеИзСпеки()
    {
        // config.toml харнеса может оказаться строже — показываем фактическую политику
        var (_, _, _, init) = await CodexTestRun.StartAsync(CodexTestRun.Spec(mode: PermissionMode.BypassPermissions), approvalPolicy: "never", sandbox: "dangerFullAccess");
        Assert.Equal(PermissionMode.BypassPermissions, init.PermissionMode);

        (_, _, _, init) = await CodexTestRun.StartAsync(CodexTestRun.Spec(), approvalPolicy: "untrusted", sandbox: "readOnly");
        Assert.Equal(PermissionMode.Default, init.PermissionMode);

        (_, _, _, init) = await CodexTestRun.StartAsync(CodexTestRun.Spec(), approvalPolicy: "onRequest", sandbox: "readOnly");
        Assert.Equal(PermissionMode.Plan, init.PermissionMode);
    }

    [Fact]
    public async Task ПромптСпеки_УходитХодомПослеОтветаНити()
    {
        var (launcher, _, _, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec(prompt: "Привет"));
        await CodexTestRun.WaitForFrameAsync(launcher.Server, "turn/start"); // ход уходит маппером после ответа нити

        var turn = CodexTestRun.Frame(launcher.Server, "turn/start");
        var parameters = turn.Get("params")!.Value;
        Assert.Equal(CodexTestRun.ThreadId, parameters.String("threadId"));
        Assert.Equal("""[{"type":"text","text":"Привет","text_elements":[]}]""", parameters.Get("input")!.Value.GetRawText());
        Assert.Equal(3, turn.GetProperty("id").GetInt64()); // 1 initialize, 2 thread/start, 3 — ход
        Assert.Equal(["initialize", "initialized", "thread/start", "turn/start"], CodexTestRun.Frames(launcher.Server).Select(f => f.String("method")));
    }

    [Fact]
    public async Task БезПромпта_ХодаНет()
    {
        var (launcher, _, _, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());

        Assert.DoesNotContain(CodexTestRun.Frames(launcher.Server), f => f.String("method") == "turn/start");
    }

    [Fact]
    public async Task Resume_ThreadResumeСIdНитиИТойЖеПолитикой()
    {
        var (launcher, _, _, init) = await CodexTestRun.StartAsync(CodexTestRun.Spec(prompt: "Продолжаем", mode: PermissionMode.Plan, resumeId: "thr_old"));

        await CodexTestRun.WaitForFrameAsync(launcher.Server, "turn/start");
        var resume = CodexTestRun.Frame(launcher.Server, "thread/resume");
        var parameters = resume.Get("params")!.Value;
        Assert.Equal("thr_old", parameters.String("threadId"));
        Assert.Equal("onRequest", parameters.String("approvalPolicy"));
        Assert.Equal("read-only", parameters.String("sandbox"));
        Assert.Equal(CodexTestRun.WorkingDirectory, parameters.String("cwd"));
        Assert.Equal(JsonValueKind.Undefined, CodexTestRun.Frame(launcher.Server, "thread/start").ValueKind);
        Assert.Equal(CodexTestRun.ThreadId, init.HarnessSessionId); // новая (та же) нить — id из ответа
        Assert.NotEqual(JsonValueKind.Undefined, (await CodexTestRun.WaitForFrameAsync(launcher.Server, "turn/start")).ValueKind);
    }

    [Fact]
    public async Task УмерДоОтветаНити_HarnessStartExceptionИСмертьСессии()
    {
        var launcher = new FakeAppServerLauncher("thread panicked");
        var adapter = new CodexAdapter(launcher);
        var run = await adapter.StartAsync(CodexTestRun.Spec(), Ct);
        launcher.Server.End(101);

        var error = await Assert.ThrowsAsync<HarnessStartException>(() => run.Init.WaitAsync(TimeSpan.FromSeconds(5), Ct));
        Assert.Equal(101, error.ExitCode);
        Assert.Contains("thread panicked", error.StderrTail);
        var events = await CodexTestRun.CollectAsync(run.Events);
        Assert.Equal([Kinds.ProcessState, Kinds.ProcessState, Kinds.SessionEnd], CodexTestRun.KindsOf(events));
        Assert.Equal(SessionEndReason.ProcessExited, CodexTestRun.Single<SessionEndEvent>(events).Reason);
        Assert.Equal(101, events.OfType<ProcessStateEvent>().Single(e => e.State == ProcessState.Exited).ExitCode);
    }

    [Fact]
    public async Task НитьНеСоздалась_ОшибкаЗапросаВHarnessStartException()
    {
        var launcher = new FakeAppServerLauncher();
        // initialize проходит, thread/start — ошибка: адаптер продолжил рукопожатие, но нити нет
        launcher.Server.Respond = line => FakeAppServer.Method(line) switch
        {
            "initialize" => [FakeAppServer.Result(line, "{}")],
            "initialized" => [],
            _ => ["{\"id\":" + JsonDocument.Parse(line).RootElement.GetProperty("id").GetRawText() + ",\"error\":{\"code\":-32000,\"message\":\"model not found\"}}"],
        };
        var adapter = new CodexAdapter(launcher);
        var run = await adapter.StartAsync(CodexTestRun.Spec(prompt: "x"), Ct);

        var error = await Assert.ThrowsAsync<HarnessStartException>(() => run.Init.WaitAsync(TimeSpan.FromSeconds(5), Ct));
        Assert.Contains("model not found", error.Message);
        Assert.Null(error.ExitCode);
    }

    [Fact]
    public void Capabilities_ТоЧтоОтдаётAppServer_БезSlashКоманд() =>
        Assert.Equal(["thinking", "usage", "fileEdit", "command", "approval", "interrupt", "resume"], CodexCapabilities.All.Names());
}

/// <summary>Наш чип прав → approvalPolicy + sandbox в thread/start (АДР-007).</summary>
public class CodexPolicyTests
{
    [Theory]
    [InlineData(PermissionMode.Default, "untrusted", "read-only")]
    [InlineData(PermissionMode.AcceptEdits, "onRequest", "workspace-write")]
    [InlineData(PermissionMode.Plan, "onRequest", "read-only")]
    [InlineData(PermissionMode.BypassPermissions, "never", "danger-full-access")]
    [InlineData(null, "untrusted", "read-only")]
    public async Task РежимПрав_ПереводитсяВПолитикуCodex(PermissionMode? mode, string approvalPolicy, string sandbox)
    {
        var (launcher, _, _, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec(mode: mode));

        var thread = CodexTestRun.Frame(launcher.Server, "thread/start").Get("params")!.Value;
        Assert.Equal((approvalPolicy, sandbox), (thread.String("approvalPolicy"), thread.String("sandbox")));
    }
}
