using Rharness.Adapters.Claude;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude.Tests;

/// <summary>Апрувы: control_request can_use_tool → событие approval (pending); ответ адаптера → control_response в stdin и событие resolved.</summary>
public class ClaudeApprovalTests
{
    private const string RequestId = "7480d1ab-001d-4ff4-b0ce-20f68258d459";

    /// <summary>Прогон с ответом на апрув в момент, когда он приходит (сценарий ждёт ответа, прежде чем продолжить).</summary>
    private static async Task<(FakeHarnessProcess Process, List<SessionEvent> Events)> RunWithAnswerAsync(string fixture, ApprovalDecision decision)
    {
        var lines = AdapterTestRun.Fixture(fixture);
        var launcher = new FakeProcessLauncher(0, "", lines[0], lines[1], lines[2], new AwaitStdin(), lines[3], lines[4], lines[5]);
        var adapter = new ClaudeAdapter(launcher);
        var run = await adapter.StartAsync(AdapterTestRun.Spec(), TestContext.Current.CancellationToken);
        var events = new List<SessionEvent>();
        await foreach (var evt in run.Events.WithCancellation(TestContext.Current.CancellationToken))
        {
            events.Add(evt);
            if (evt is ApprovalEvent { Status: ApprovalStatus.Pending } pending)
            {
                await adapter.RespondApprovalAsync(pending.ApprovalId, decision, TestContext.Current.CancellationToken);
            }
        }

        return (launcher.Process!, events);
    }

    [Fact]
    public async Task ЗапросПрав_СобытиеPending_ОтветAllowУходитВStdin_ЗатемResolved()
    {
        var (process, events) = await RunWithAnswerAsync("approval-allow.jsonl", ApprovalDecision.Allow);

        Assert.Equal(
            [Kinds.ProcessState, Kinds.ToolStart, Kinds.Command, Kinds.Approval, Kinds.Approval, Kinds.ToolEnd, Kinds.TextDelta,
             Kinds.Usage, Kinds.TurnEnd, Kinds.ProcessState, Kinds.SessionEnd],
            AdapterTestRun.KindsOf(events));

        var pending = events.OfType<ApprovalEvent>().First();
        Assert.Equal(RequestId, pending.ApprovalId);
        Assert.Equal("Bash", pending.Tool);
        Assert.Equal(ApprovalStatus.Pending, pending.Status);
        Assert.Equal("""{"command":"node -e \"console.log('probe2')\"","description":"Run node command printing probe2"}""", pending.Input.GetRawText());
        Assert.Equal("Запустить команду: node -e \"console.log('probe2')\"", pending.Description);

        var resolved = events.OfType<ApprovalEvent>().Last();
        Assert.Equal(pending.ApprovalId, resolved.ApprovalId);
        Assert.Equal(pending.Tool, resolved.Tool);
        Assert.Equal(ApprovalStatus.Resolved, resolved.Status);
        Assert.Equal(ApprovalDecision.Allow, resolved.Decision);
        Assert.Null(resolved.Reason);

        Assert.Equal(
            $$$$$"""{"type":"control_response","response":{"subtype":"success","request_id":"{{{{{RequestId}}}}}","response":{"behavior":"allow","updated_input":{"command":"node -e \"console.log('probe2')\"","description":"Run node command printing probe2"}}}}""",
            process.StdinText.Trim());
        Assert.False(AdapterTestRun.Single<ToolEndEvent>(events).IsError);
    }

    [Fact]
    public async Task Отказ_DenyССообщение_ИнструментЗаканчиваетсяОшибкой()
    {
        var (process, events) = await RunWithAnswerAsync("approval-deny.jsonl", ApprovalDecision.Deny);
        Assert.Equal(ApprovalDecision.Deny, events.OfType<ApprovalEvent>().Last().Decision);
        Assert.Contains("\"behavior\":\"deny\",\"message\":\"Отказано пользователем\"", process.StdinText, StringComparison.Ordinal);
        var end = AdapterTestRun.Single<ToolEndEvent>(events);
        Assert.True(end.IsError);
        Assert.Equal("Отказано пользователем", end.Output);
    }

    [Fact]
    public async Task AllowForSessionИAllowAlways_ХарнесуУходятКакAllow()
    {
        foreach (var decision in new[] { ApprovalDecision.AllowForSession, ApprovalDecision.AllowAlways })
        {
            var (process, _) = await RunWithAnswerAsync("approval-allow.jsonl", decision);
            Assert.Contains("\"behavior\":\"allow\"", process.StdinText, StringComparison.Ordinal);
            Assert.DoesNotContain("deny", process.StdinText, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ОтветНаНезвестныйАпрув_Ошибка()
    {
        var adapter = new ClaudeAdapter(new FakeProcessLauncher(AdapterTestRun.Fixture("approval-allow.jsonl")));
        var run = await adapter.StartAsync(AdapterTestRun.Spec(), TestContext.Current.CancellationToken);
        await AdapterTestRun.CollectAsync(run.Events);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => adapter.RespondApprovalAsync("nope", ApprovalDecision.Allow, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task АпрувБезОтвета_ЗакрываетсяВКонцеХодаБезРешения()
    {
        var launcher = new FakeProcessLauncher(AdapterTestRun.Fixture("approval-deny.jsonl"));
        var (process, events) = await AdapterTestRun.RunAsync(launcher);
        var resolved = events.OfType<ApprovalEvent>().Last();
        Assert.Equal(ApprovalStatus.Resolved, resolved.Status);
        Assert.Null(resolved.Decision);
        Assert.Equal(ApprovalReason.Policy, resolved.Reason);
        Assert.Equal(string.Empty, process.StdinText);
    }
}
