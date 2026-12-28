using Rharness.Adapters;
using Rharness.Adapters.Codex;
using Rharness.Protocol;

namespace Rharness.Adapters.Codex.Tests;

/// <summary>
/// Прерывание (docs/protocol.md, раздел 5 и 8): <c>turn/interrupt</c> с id нити и активного хода (id приходит
/// с <c>turn/started</c>); <c>turn/completed</c> со статусом interrupted → <c>turnEnd interrupted</c>, ожидающий апрув
/// закрывается с reason interrupted. Прерывание вне хода — кадр всё равно уходит (сервер ответит ошибкой — событием error).
/// </summary>
public class CodexInterruptTests
{
    private const string T = "thr_abc";

    [Fact]
    public async Task Interrupt_КадрСТurnId_ХодЗакрываетсяКакInterrupted_АпрувЗакрыт()
    {
        var (launcher, adapter, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec(prompt: "Долго"));
        await CodexTestRun.WaitForFrameAsync(launcher.Server, "turn/start"); // turn/started пришёл — id хода известен
        await launcher.Server.EmitAsync("{\"id\":41,\"method\":\"item/commandExecution/requestApproval\",\"params\":{\"threadId\":\"thr_abc\",\"turnId\":\"turn_1\",\"itemId\":\"cmd_1\",\"startedAtMs\":1,\"command\":\"sleep 100\"}}");
        await CodexTestRun.TakeAsync(run.Events, 2); // processState, approval pending

        await adapter.InterruptAsync(TestContext.Current.CancellationToken);
        var frame = await CodexTestRun.WaitForFrameAsync(launcher.Server, "turn/interrupt");
        Assert.Equal("""{"id":4,"method":"turn/interrupt","params":{"threadId":"thr_abc","turnId":"turn_1"}}""", launcher.Server.Requests.Single(l => FakeAppServer.Method(l) == "turn/interrupt")); // 1 initialize, 2 thread/start, 3 turn/start
        Assert.Equal(CodexTestRun.ThreadId, frame.Get("params")!.Value.String("threadId"));

        await launcher.Server.EmitAsync("{\"method\":\"turn/completed\",\"params\":{\"threadId\":\"thr_abc\",\"turn\":{\"id\":\"turn_1\",\"items\":[],\"status\":\"interrupted\",\"error\":null,\"durationMs\":120}}}");
        launcher.Server.End(0);

        var rest = await CodexTestRun.CollectAsync(run.Events);
        Assert.Equal([Kinds.Approval, Kinds.TurnEnd, Kinds.ProcessState, Kinds.SessionEnd], CodexTestRun.KindsOf(rest));
        var closed = Assert.Single(rest.OfType<ApprovalEvent>());
        Assert.Equal((null, ApprovalReason.Interrupted), (closed.Decision, closed.Reason));
        var end = Assert.Single(rest.OfType<TurnEndEvent>());
        Assert.Equal((120, StopReason.Interrupted), (end.DurationMs, end.StopReason));
    }

    [Fact]
    public async Task InterruptСнаружиХода_КадрСПустымTurnId_ОшибкаОтветаСобытием()
    {
        var (launcher, adapter, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        launcher.Server.Respond = line => FakeAppServer.Method(line) == "turn/interrupt"
            ? ["{\"id\":" + JsonDocumentId(line) + ",\"error\":{\"code\":-32600,\"message\":\"no active turn\"}}"]
            : [];

        await adapter.InterruptAsync(TestContext.Current.CancellationToken);
        await CodexTestRun.WaitForFrameAsync(launcher.Server, "turn/interrupt");
        // запрос получен ≠ ответ записан: закрывать stdout только после того, как фейковый сервер ответил
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (launcher.Server.Answers < 1 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        launcher.Server.End(0);

        var error = Assert.Single((await CodexTestRun.CollectAsync(run.Events)).OfType<ErrorEvent>());
        Assert.Equal(("codex", "no active turn", true), (error.Code, error.Message, error.Recoverable));
    }

    private static string JsonDocumentId(string line) => System.Text.Json.JsonDocument.Parse(line).RootElement.GetProperty("id").GetRawText();
}
