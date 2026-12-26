using System.Text.Json;
using Rharness.Adapters;
using Rharness.Adapters.Claude;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude.Tests;

/// <summary>Interrupt: control_request в stdin, ответ CLI закрывает ход как interrupted (и ожидающие апрувы — reason interrupted).</summary>
public class ClaudeInterruptTests
{
    /// <summary>Ответ CLI на наш interrupt — echo request_id (форма живой пробы: {"still_queued":[]}).</summary>
    private static readonly Reply Ack = new(request => ControlResponse(request, "success", null));

    private static readonly Reply Nak = new(request => ControlResponse(request, "error", "busy"));

    private static string RequestIdOf(string frame) => JsonDocument.Parse(frame).RootElement.GetProperty("request_id").GetString()!;

    private static string ControlResponse(string request, string subtype, string? error) => HarnessJson.Build(writer =>
    {
        writer.WriteStartObject();
        writer.WriteString("type", "control_response");
        writer.WriteStartObject("response");
        writer.WriteString("subtype", subtype);
        writer.WriteString("request_id", RequestIdOf(request));
        if (error is null)
        {
            writer.WriteStartObject("response");
            writer.WriteEndObject();
        }
        else
        {
            writer.WriteString("error", error);
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    });

    private static async Task<List<SessionEvent>> RunInterruptingOnTextAsync(FakeProcessLauncher launcher, ClaudeAdapter adapter, HarnessRun run)
    {
        var events = new List<SessionEvent>();
        await foreach (var evt in run.Events.WithCancellation(TestContext.Current.CancellationToken))
        {
            events.Add(evt);
            if (evt is TextDeltaEvent)
            {
                await adapter.InterruptAsync(TestContext.Current.CancellationToken);
            }
        }

        return events;
    }

    [Fact]
    public async Task Interrupt_ЗапросУходитВStdin_ХодЗакрываетсяКакInterrupted()
    {
        var lines = AdapterTestRun.Fixture("interrupt.jsonl");
        var launcher = new FakeProcessLauncher(1, "", lines[0], lines[1], Ack, lines[2], lines[3]);
        var adapter = new ClaudeAdapter(launcher);
        var run = await adapter.StartAsync(AdapterTestRun.Spec(), TestContext.Current.CancellationToken);

        var events = await RunInterruptingOnTextAsync(launcher, adapter, run);

        Assert.Equal([Kinds.ProcessState, Kinds.TextDelta, Kinds.Usage, Kinds.TurnEnd, Kinds.ProcessState, Kinds.SessionEnd], AdapterTestRun.KindsOf(events));
        var turn = AdapterTestRun.Single<TurnEndEvent>(events);
        Assert.Equal(StopReason.Interrupted, turn.StopReason);
        Assert.Equal(4015, turn.DurationMs);
        Assert.Equal(1, events.OfType<ProcessStateEvent>().Last().ExitCode);

        var stdin = launcher.Process!.StdinText.Trim();
        Assert.StartsWith("""{"type":"control_request","request_id":"rharness-""", stdin, StringComparison.Ordinal);
        Assert.EndsWith("""request":{"subtype":"interrupt"}}""", stdin, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Interrupt_ЗакрываетОжидающийАпрувБезРешения()
    {
        var approval = AdapterTestRun.Fixture("approval-allow.jsonl");
        var interrupt = AdapterTestRun.Fixture("interrupt.jsonl");
        var launcher = new FakeProcessLauncher(1, "", approval[0], approval[1], approval[2], Ack, interrupt[3]);
        var adapter = new ClaudeAdapter(launcher);
        var run = await adapter.StartAsync(AdapterTestRun.Spec(), TestContext.Current.CancellationToken);

        var events = new List<SessionEvent>();
        await foreach (var evt in run.Events.WithCancellation(TestContext.Current.CancellationToken))
        {
            events.Add(evt);
            if (evt is ApprovalEvent { Status: ApprovalStatus.Pending })
            {
                await adapter.InterruptAsync(TestContext.Current.CancellationToken);
            }
        }

        Assert.Equal([Kinds.ProcessState, Kinds.ToolStart, Kinds.Command, Kinds.Approval, Kinds.Approval, Kinds.Usage, Kinds.TurnEnd, Kinds.ProcessState, Kinds.SessionEnd], AdapterTestRun.KindsOf(events));
        var resolved = events.OfType<ApprovalEvent>().Last();
        Assert.Equal(ApprovalStatus.Resolved, resolved.Status);
        Assert.Null(resolved.Decision);
        Assert.Equal(ApprovalReason.Interrupted, resolved.Reason);
        Assert.Equal(StopReason.Interrupted, AdapterTestRun.Single<TurnEndEvent>(events).StopReason);
        Assert.Empty(events.OfType<ErrorEvent>());
    }

    /// <summary>R0.4: прерывание во время инструмента — живой ответ 2.1.229: <c>result</c> с <c>is_error: true</c>,
    /// <c>stop_reason: "tool_use"</c>, <c>terminal_reason: "aborted_tools"</c> (не «interrupted»); ход закрывается как interrupted.</summary>
    [Fact]
    public async Task Interrupt_ВоВремяИнструмента_TerminalReasonAbortedTools_ХодInterrupted()
    {
        var abortedTool = """{"type":"user","message":{"role":"user","content":[{"type":"tool_result","content":"The user doesn't want to proceed with this tool use.","is_error":true,"tool_use_id":"call_1"}]},"tool_use_result":"User rejected tool use","session_id":"s","uuid":"u1"}""";
        var interrupted = """{"type":"user","message":{"role":"user","content":[{"type":"text","text":"[Request interrupted by user for tool use]"}]},"session_id":"s","uuid":"u2"}""";
        var result = """{"type":"result","subtype":"success","is_error":true,"num_turns":3,"stop_reason":"tool_use","terminal_reason":"aborted_tools","duration_ms":7957,"session_id":"s","usage":{"input_tokens":23966,"cache_read_input_tokens":64,"output_tokens":101}}""";
        var lines = AdapterTestRun.Fixture("tools.jsonl");
        var (_, events) = await AdapterTestRun.RunAsync(new FakeProcessLauncher(0, "", lines[0], lines[1], abortedTool, interrupted, result));

        var turn = AdapterTestRun.Single<TurnEndEvent>(events);
        Assert.Equal((StopReason.Interrupted, 7957), (turn.StopReason, turn.DurationMs));
        Assert.True(AdapterTestRun.Single<ToolEndEvent>(events).IsError);
        Assert.Empty(events.OfType<ErrorEvent>()); // is_error + interrupted — не ошибка, а прерванный ход
    }

    [Fact]
    public async Task InterruptОтклонёнCLI_СобытиеError()
    {
        var lines = AdapterTestRun.Fixture("interrupt.jsonl");
        var launcher = new FakeProcessLauncher(0, "", lines[0], lines[1], Nak);
        var adapter = new ClaudeAdapter(launcher);
        var run = await adapter.StartAsync(AdapterTestRun.Spec(), TestContext.Current.CancellationToken);

        var events = await RunInterruptingOnTextAsync(launcher, adapter, run);

        var error = AdapterTestRun.Single<ErrorEvent>(events);
        Assert.Equal("interrupt", error.Code);
        Assert.Contains("busy", error.Message, StringComparison.Ordinal);
        Assert.True(error.Recoverable);
        Assert.Equal(SessionEndReason.ProcessExited, AdapterTestRun.Single<SessionEndEvent>(events).Reason);
    }
}
