using Rharness.Adapters;
using Rharness.Adapters.Codex;
using Rharness.Protocol;

namespace Rharness.Adapters.Codex.Tests;

/// <summary>
/// Запросы прав от app-server (раздел 5 и 8): входящий запрос с id → событие approval pending; решение человека →
/// результат <c>{"decision"}</c> с тем же id; конец хода, interrupt и serverRequest/resolved закрывают ожидающее;
/// чужой запрос получает ошибку -32601.
/// </summary>
public class CodexApprovalTests
{
    private const string T = "thr_abc";

    private static string Request(string id, string method, string parameters) =>
        "{\"id\":" + id + ",\"method\":\"" + method + "\",\"params\":" + parameters + "}";

    [Fact]
    public async Task КомандаНуждаетсяВПравах_PendingПоЗапросу_ОтветCTемЖеId()
    {
        var (launcher, adapter, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        await launcher.Server.EmitAsync(Request("7", "item/commandExecution/requestApproval",
            $"{{\"threadId\":\"{T}\",\"turnId\":\"turn_1\",\"itemId\":\"cmd_1\",\"startedAtMs\":1,\"reason\":\"needs approval\",\"command\":\"dotnet test\",\"cwd\":\"C:\\\\work\\\\app\"}}"));
        var pending = (await CodexTestRun.TakeAsync(run.Events, 2))[1];

        var approval = Assert.IsType<ApprovalEvent>(pending);
        Assert.Equal(("7", "shell", ApprovalStatus.Pending), (approval.ApprovalId, approval.Tool, approval.Status));
        Assert.Equal("dotnet test", approval.Input.String("command"));
        Assert.Equal("Запустить команду: dotnet test", approval.Description);

        await adapter.RespondApprovalAsync("7", ApprovalDecision.Allow, TestContext.Current.CancellationToken);
        var frame = await CodexTestRun.WaitForResponseAsync(launcher.Server, "7");
        Assert.Equal("""{"id":7,"result":{"decision":"accept"}}""", frame.GetRawText());
        var resolved = Assert.IsType<ApprovalEvent>(Assert.Single(await CodexTestRun.TakeAsync(run.Events, 1))); // канал читается дальше — берём следующее
        Assert.Equal((ApprovalStatus.Resolved, ApprovalDecision.Allow), (resolved.Status, resolved.Decision));
    }

    [Theory]
    [InlineData(ApprovalDecision.Deny, "decline")]
    [InlineData(ApprovalDecision.AllowForSession, "acceptForSession")]
    [InlineData(ApprovalDecision.AllowAlways, "acceptForSession")] // «на сессию» — политика сборки 1, память у супервизора
    public async Task РешенияЧеловека_Переводятся(ApprovalDecision decision, string wire)
    {
        var (launcher, adapter, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        await launcher.Server.EmitAsync(Request("\"abc\"", "item/commandExecution/requestApproval",
            $"{{\"threadId\":\"{T}\",\"turnId\":\"turn_1\",\"itemId\":\"cmd_1\",\"startedAtMs\":1,\"command\":\"rm -rf /\"}}")); // id строкой — approvalId без кавычек
        await CodexTestRun.TakeAsync(run.Events, 2);

        await adapter.RespondApprovalAsync("abc", decision, TestContext.Current.CancellationToken);

        var frame = await CodexTestRun.WaitForResponseAsync(launcher.Server, "\"abc\""); // на проводе — как пришло, в кавычках
        Assert.Equal("{\"id\":\"abc\",\"result\":{\"decision\":\"" + wire + "\"}}", frame.GetRawText());
    }

    [Fact]
    public async Task Правки_Апрув_АргументыИзЭлемента()
    {
        var (launcher, _, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        await launcher.Server.EmitAsync("{\"method\":\"item/started\",\"params\":{\"threadId\":\"thr_abc\",\"turnId\":\"turn_1\",\"startedAtMs\":1,\"item\":{\"type\":\"fileChange\",\"id\":\"fc_1\",\"status\":\"inProgress\",\"changes\":[{\"path\":\"C:\\\\work\\\\app\\\\a.cs\",\"kind\":\"update\",\"diff\":\"@@\\n-a\\n+b\\n\"}]}}}");
        await launcher.Server.EmitAsync(Request("9", "item/fileChange/requestApproval", $"{{\"threadId\":\"{T}\",\"turnId\":\"turn_1\",\"itemId\":\"fc_1\",\"startedAtMs\":1,\"reason\":\"write outside workspace\",\"grantRoot\":\"C:\\\\work\"}}"));
        var approval = Assert.IsType<ApprovalEvent>((await CodexTestRun.TakeAsync(run.Events, 3))[2]);

        Assert.Equal(("9", "apply_patch", ApprovalStatus.Pending), (approval.ApprovalId, approval.Tool, approval.Status));
        Assert.Equal("""["C:\\work\\app\\a.cs"]""", approval.Input.Get("changes")!.Value.GetRawText());
        Assert.Equal("Изменить файлы: C:\\work\\app\\a.cs", approval.Description);
    }

    [Fact]
    public async Task КонецХодаЗакрываетОжидающее_БезРешения()
    {
        var (launcher, _, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        await launcher.Server.EmitAsync(Request("3", "item/commandExecution/requestApproval", $"{{\"threadId\":\"{T}\",\"turnId\":\"turn_1\",\"itemId\":\"cmd_1\",\"startedAtMs\":1,\"command\":\"ls\"}}"));
        await CodexTestRun.TakeAsync(run.Events, 2);
        await launcher.Server.EmitAsync("{\"method\":\"turn/completed\",\"params\":{\"threadId\":\"thr_abc\",\"turn\":{\"id\":\"turn_1\",\"items\":[],\"status\":\"failed\",\"error\":{\"message\":\"aborted\"}}}}");
        launcher.Server.End(0);

        var events = await CodexTestRun.CollectAsync(run.Events);
        var resolved = events.OfType<ApprovalEvent>().Single(e => e.Status == ApprovalStatus.Resolved);
        Assert.Null(resolved.Decision);
        Assert.Equal(ApprovalReason.Policy, resolved.Reason);
        Assert.DoesNotContain(launcher.Server.Requests, line => line.Contains("\"decision\"")); // ответа харнесу не было
    }

    [Fact]
    public async Task ServerRequestResolved_ЗакрываетОжидающее()
    {
        var (launcher, _, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        await launcher.Server.EmitAsync(Request("5", "item/commandExecution/requestApproval", $"{{\"threadId\":\"{T}\",\"turnId\":\"turn_1\",\"itemId\":\"cmd_1\",\"startedAtMs\":1,\"command\":\"ls\"}}"));
        await CodexTestRun.TakeAsync(run.Events, 2);
        await launcher.Server.EmitAsync("{\"method\":\"serverRequest/resolved\",\"params\":{\"threadId\":\"thr_abc\",\"requestId\":\"5\"}}");
        launcher.Server.End(0);

        var resolved = (await CodexTestRun.CollectAsync(run.Events)).OfType<ApprovalEvent>().Single(e => e.Status == ApprovalStatus.Resolved);
        Assert.Equal((null, ApprovalReason.Policy), (resolved.Decision, resolved.Reason));
    }

    [Fact]
    public async Task СмертьПроцесса_ЗакрываетОжидающее()
    {
        var (launcher, _, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        await launcher.Server.EmitAsync(Request("5", "item/commandExecution/requestApproval", $"{{\"threadId\":\"{T}\",\"turnId\":\"turn_1\",\"itemId\":\"cmd_1\",\"startedAtMs\":1,\"command\":\"ls\"}}"));
        await CodexTestRun.TakeAsync(run.Events, 2);
        launcher.Server.End(0);

        var rest = await CodexTestRun.CollectAsync(run.Events); // после processState и pending
        Assert.Equal([Kinds.ProcessState, Kinds.Approval, Kinds.SessionEnd], CodexTestRun.KindsOf(rest)); // смерть → exited, потом закрытие апрувов
        Assert.Equal(ApprovalReason.Policy, Assert.Single(rest.OfType<ApprovalEvent>()).Reason);
    }

    [Fact]
    public async Task ЧужойЗапрос_ОтветОшибкой()
    {
        var (launcher, _, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        await launcher.Server.EmitAsync(Request("11", "item/tool/requestUserInput", $"{{\"threadId\":\"{T}\",\"turnId\":\"turn_1\",\"questions\":[]}}"));
        var frame = await CodexTestRun.WaitForResponseAsync(launcher.Server, "11");
        Assert.Equal(-32601, frame.Get("error")!.Value.GetProperty("code").GetInt32());
        launcher.Server.End(0);
        Assert.DoesNotContain(await CodexTestRun.CollectAsync(run.Events), e => e is ApprovalEvent { Status: ApprovalStatus.Pending });
    }

    [Fact]
    public async Task ОтветНаНезвестныйАпрув_Исключение()
    {
        var (_, adapter, _, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            adapter.RespondApprovalAsync("404", ApprovalDecision.Allow, TestContext.Current.CancellationToken));
    }
}
