using Rharness.Adapters;
using Rharness.Adapters.Claude;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude.Tests;

/// <summary>Жизненный цикл: смерть процесса (после и до init), битые строки, ошибочный ход, освобождение, guard-ы запуска.</summary>
public class ClaudeLifecycleTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task ПроцессУмерПосредиХода_ProcessStateСКодомИХвостомStderr_ЗатемSessionEnd()
    {
        var launcher = new FakeProcessLauncher(AdapterTestRun.Fixture("death.jsonl"), exitCode: 1, stderr: "Error: boom\r\n    at run (cli.js:1)");
        var (_, events) = await AdapterTestRun.RunAsync(launcher);

        Assert.Equal([Kinds.ProcessState, Kinds.TextDelta, Kinds.ProcessState, Kinds.SessionEnd], AdapterTestRun.KindsOf(events));
        var exited = events.OfType<ProcessStateEvent>().Last();
        Assert.Equal(ProcessState.Exited, exited.State);
        Assert.Equal(1, exited.ExitCode);
        Assert.Equal("exited", exited.Reason);
        Assert.Equal("Error: boom\r\n    at run (cli.js:1)", exited.StderrTail);
        Assert.Equal(SessionEndReason.ProcessExited, AdapterTestRun.Single<SessionEndEvent>(events).Reason);
        Assert.Empty(events.OfType<TurnEndEvent>());
    }

    [Fact]
    public async Task ПроцессУмерДоИнит_InitПадаетСКодомВыходаИХвостом()
    {
        var launcher = new FakeProcessLauncher([], exitCode: 127, stderr: "claude: command not found");
        var adapter = new ClaudeAdapter(launcher);
        var run = await adapter.StartAsync(AdapterTestRun.Spec("привет"), TestContext.Current.CancellationToken);

        var error = await Assert.ThrowsAsync<HarnessStartException>(() => run.Init.WaitAsync(Timeout, TestContext.Current.CancellationToken));
        Assert.Equal(127, error.ExitCode);
        Assert.Equal("claude: command not found", error.StderrTail);

        var events = await AdapterTestRun.CollectAsync(run.Events);
        Assert.Equal([Kinds.ProcessState, Kinds.ProcessState, Kinds.SessionEnd], AdapterTestRun.KindsOf(events));
        Assert.Equal(127, events.OfType<ProcessStateEvent>().Last().ExitCode);
        // промпт уходит сразу при запуске — до того, как процесс умер
        Assert.Equal("""{"type":"user","message":{"role":"user","content":"привет"}}""", launcher.Process!.StdinText.Trim());
    }

    [Fact]
    public async Task БитаяСтрока_СобытиеError_ПотокПродолжается()
    {
        var (_, events) = await AdapterTestRun.RunAsync(new FakeProcessLauncher(AdapterTestRun.Fixture("bad-line.jsonl")));

        Assert.Equal(
            [Kinds.ProcessState, Kinds.Error, Kinds.Error, Kinds.TextDelta, Kinds.Usage, Kinds.TurnEnd, Kinds.ProcessState, Kinds.SessionEnd],
            AdapterTestRun.KindsOf(events));
        var errors = events.OfType<ErrorEvent>().ToList();
        Assert.All(errors, e => Assert.Equal("malformed_output", e.Code));
        Assert.All(errors, e => Assert.True(e.Recoverable));
        Assert.Equal("this is not json at all", errors[0].Detail);
        Assert.Equal("[1,2,3]", errors[1].Detail);
        Assert.Equal("всё хорошо", AdapterTestRun.Single<TextDeltaEvent>(events).Text);
        Assert.Equal(StopReason.EndTurn, AdapterTestRun.Single<TurnEndEvent>(events).StopReason);
    }

    [Fact]
    public async Task ОшибкаХода_ErrorВосстановимый_ЗатемTurnEndСОшибка()
    {
        var (_, events) = await AdapterTestRun.RunAsync(new FakeProcessLauncher(AdapterTestRun.Fixture("error-result.jsonl")));

        Assert.Equal([Kinds.ProcessState, Kinds.TextDelta, Kinds.Usage, Kinds.Error, Kinds.TurnEnd, Kinds.ProcessState, Kinds.SessionEnd], AdapterTestRun.KindsOf(events));
        var usage = AdapterTestRun.Single<UsageEvent>(events);
        Assert.Equal(1000, usage.InputTokens);
        Assert.Equal(50, usage.OutputTokens);
        Assert.Equal(500, usage.CacheReadTokens);
        Assert.Equal(0, usage.CacheWriteTokens);
        Assert.Equal(1550, usage.ContextUsedTokens);

        var error = AdapterTestRun.Single<ErrorEvent>(events);
        Assert.Equal("error_max_turns", error.Code);
        Assert.Equal("Reached max turns", error.Message);
        Assert.True(error.Recoverable);

        var turn = AdapterTestRun.Single<TurnEndEvent>(events);
        Assert.Equal(StopReason.Error, turn.StopReason);
        Assert.Equal(90000, turn.DurationMs);
    }

    [Fact]
    public async Task Освобождение_УбиваетПроцесс_ИДописываетЗакрытие()
    {
        var lines = AdapterTestRun.Fixture("text-turn.jsonl");
        var launcher = new FakeProcessLauncher(0, "", lines[0], new AwaitStdin());
        var adapter = new ClaudeAdapter(launcher);
        var run = await adapter.StartAsync(AdapterTestRun.Spec(), TestContext.Current.CancellationToken);
        await run.Init.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        var collecting = AdapterTestRun.CollectAsync(run.Events);
        await adapter.DisposeAsync();
        var events = await collecting.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        Assert.True(launcher.Process!.Disposed);
        Assert.Equal([Kinds.ProcessState, Kinds.ProcessState, Kinds.SessionEnd], AdapterTestRun.KindsOf(events));
        Assert.Equal("closed", events.OfType<ProcessStateEvent>().Last().Reason);
        Assert.Equal(SessionEndReason.Closed, AdapterTestRun.Single<SessionEndEvent>(events).Reason);
    }

    [Fact]
    public async Task Resume_ФлагResumeВКоманднойСтроке_ВторойЗапуск_Запрещён()
    {
        // R0.5: продолжение сессии харнеса — id из init прошлой сессии уходит в --resume; capabilities содержат resume
        var launcher = new FakeProcessLauncher(AdapterTestRun.Fixture("text-turn.jsonl"));
        var adapter = new ClaudeAdapter(launcher);
        var run = await adapter.StartAsync(AdapterTestRun.Spec(prompt: "продолжай") with { ResumeId = "4375a7c8" }, TestContext.Current.CancellationToken);
        await run.Init.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        var arguments = launcher.Arguments;
        var index = arguments.ToList().IndexOf("--resume");
        Assert.True(index > 0, "--resume нет в: " + string.Join(' ', arguments));
        Assert.Equal("4375a7c8", arguments[index + 1]);
        Assert.Contains(Capabilities.ResumeCap, adapter.Capabilities.Names());
        await Assert.ThrowsAsync<InvalidOperationException>(() => adapter.StartAsync(AdapterTestRun.Spec(), TestContext.Current.CancellationToken));
        await adapter.DisposeAsync();
        await AdapterTestRun.CollectAsync(run.Events);
    }
}
