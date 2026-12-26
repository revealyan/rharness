using Rharness.Adapters;
using Rharness.Adapters.Claude;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude.Tests;

/// <summary>
/// Ход с текстом и размышлением: init → данные для session/start (промпт уходит сразу при запуске — CLI присылает
/// init только с началом хода); assistant → thinkingDelta,
/// thinkingEnd, textDelta; result → usage, turnEnd; конец потока → processState, sessionEnd.
/// </summary>
public class ClaudeTurnTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task ХодСТекстом_СобытияПоПорядку()
    {
        var (_, events) = await AdapterTestRun.RunAsync(new FakeProcessLauncher(AdapterTestRun.Fixture("text-turn.jsonl")));

        Assert.Equal(
            [Kinds.ProcessState, Kinds.ThinkingDelta, Kinds.ThinkingEnd, Kinds.TextDelta, Kinds.Usage, Kinds.TurnEnd, Kinds.ProcessState, Kinds.SessionEnd],
            AdapterTestRun.KindsOf(events));
        Assert.StartsWith("Пользователь просит", AdapterTestRun.Single<ThinkingDeltaEvent>(events).Text);
        Assert.Equal(0, AdapterTestRun.Single<ThinkingEndEvent>(events).DurationMs);
        Assert.Equal("Готов", AdapterTestRun.Single<TextDeltaEvent>(events).Text);

        var usage = AdapterTestRun.Single<UsageEvent>(events);
        Assert.Equal(24615, usage.InputTokens);
        Assert.Equal(80, usage.OutputTokens);
        Assert.Equal(0, usage.CacheReadTokens);
        Assert.Equal(0, usage.CacheWriteTokens);
        Assert.Equal(24695, usage.ContextUsedTokens);
        Assert.Equal(1000000, usage.ContextWindowTokens);

        var turn = AdapterTestRun.Single<TurnEndEvent>(events);
        Assert.Equal(7948, turn.DurationMs);
        Assert.Equal(StopReason.EndTurn, turn.StopReason);

        var running = events.OfType<ProcessStateEvent>().First();
        Assert.Equal(ProcessState.Running, running.State);
        Assert.Equal(4242, running.Pid);
        var exited = events.OfType<ProcessStateEvent>().Last();
        Assert.Equal(ProcessState.Exited, exited.State);
        Assert.Equal(0, exited.ExitCode);
        Assert.Equal("exited", exited.Reason);
        Assert.Equal(string.Empty, exited.StderrTail);
        Assert.Equal(SessionEndReason.ProcessExited, AdapterTestRun.Single<SessionEndEvent>(events).Reason);
    }

    [Fact]
    public async Task Seq_СПервогоБезПропусков_ИСессияИзСпеки()
    {
        var (_, events) = await AdapterTestRun.RunAsync(new FakeProcessLauncher(AdapterTestRun.Fixture("text-turn.jsonl")));
        Assert.Equal(Enumerable.Range(1, events.Count).Select(i => (long)i), events.Select(e => e.Seq));
        Assert.All(events, e => Assert.Equal(AdapterTestRun.SessionId, e.SessionId));
        Assert.All(events, e => Assert.Equal(DateTimeKind.Utc, e.At.Kind));
    }

    [Fact]
    public async Task Init_ДанныеДляSessionStart_ПромптУходитСразуПриЗапуске()
    {
        var launcher = new FakeProcessLauncher(AdapterTestRun.Fixture("text-turn.jsonl"));
        var adapter = new ClaudeAdapter(launcher);
        var run = await adapter.StartAsync(AdapterTestRun.Spec("ответь одним словом"), TestContext.Current.CancellationToken);

        var init = await run.Init.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Assert.Equal("glm-5.3[1m]", init.Model);
        Assert.Equal(PermissionMode.Default, init.PermissionMode);
        Assert.Equal(@"C:\work\app", init.Cwd);
        Assert.Equal("4375a7c8-9733-4f40-84a6-34842bafd8e6", init.HarnessSessionId);
        Assert.Equal("2.1.229", init.Version);
        Assert.Equal(["interrupt_receipt_v1", "interrupt_cancel_queued_v1", "msg_lifecycle_v1"], init.ProtocolCapabilities);

        await AdapterTestRun.CollectAsync(run.Events);
        Assert.Equal("""{"type":"user","message":{"role":"user","content":"ответь одним словом"}}""", launcher.Process!.StdinText.Trim());
    }

    [Fact]
    public async Task КоманднаяСтрокаМашинногоРежима_ИзСпеки()
    {
        var launcher = new FakeProcessLauncher(AdapterTestRun.Fixture("text-turn.jsonl"));
        var adapter = new ClaudeAdapter(launcher);
        await AdapterTestRun.CollectAsync((await adapter.StartAsync(AdapterTestRun.Spec(model: "sonnet", mode: PermissionMode.AcceptEdits), TestContext.Current.CancellationToken)).Events);

        Assert.Equal(@"C:\harness\claude.exe", launcher.Start!.FileName);
        Assert.Equal(AdapterTestRun.WorkingDirectory, launcher.Start.WorkingDirectory);
        Assert.Equal(
            ["-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose", "--include-partial-messages",
             "--permission-prompt-tool", "stdio", "--model", "sonnet", "--permission-mode", "acceptEdits"],
            launcher.Arguments);
    }

    [Fact]
    public async Task ПовторныйInitПередВторымХодом_Игнорируется()
    {
        var lines = AdapterTestRun.Fixture("text-turn.jsonl");
        var launcher = new FakeProcessLauncher(0, "", lines[0], new AwaitStdin(), lines[0], lines[3], lines[5]);
        var adapter = new ClaudeAdapter(launcher);
        var run = await adapter.StartAsync(AdapterTestRun.Spec(), TestContext.Current.CancellationToken);
        await run.Init.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        await adapter.SendMessageAsync(new UserInput("ещё"), TestContext.Current.CancellationToken);
        var events = await AdapterTestRun.CollectAsync(run.Events);
        Assert.Equal("Готов", AdapterTestRun.Single<TextDeltaEvent>(events).Text);
        Assert.Equal([Kinds.ProcessState, Kinds.TextDelta, Kinds.Usage, Kinds.TurnEnd, Kinds.ProcessState, Kinds.SessionEnd], AdapterTestRun.KindsOf(events));
        Assert.Equal("""{"type":"user","message":{"role":"user","content":"ещё"}}""", launcher.Process!.StdinText.Trim());
    }
}
