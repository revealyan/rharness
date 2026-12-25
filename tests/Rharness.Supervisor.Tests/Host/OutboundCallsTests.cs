using System.Text.Json;
using System.Text.Json.Nodes;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>Исходящие вызовы на фейковом клиенте (StringWriter — «оболочка»): запрос апрува → подтверждение → решение; таймаут → deny; уведомления строкой.</summary>
public class OutboundCallsTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static readonly ApprovalRequestParams Request = new(
        "a_01", "s_7f3a", "Bash", HostTest.Element("""{"command":"dotnet test"}"""), "Запустить команду: dotnet test", 10_000);

    private static (OutboundCalls Outbound, StringWriter Output) Create()
    {
        var output = new StringWriter();
        return (new OutboundCalls(new RpcWriter(output)), output);
    }

    [Fact]
    public async Task ЗапросАпрува_УходитКадромСоСвоимId_ИЖдётРешения()
    {
        var (outbound, output) = Create();
        var pending = outbound.RequestApprovalAsync(Request, Ct);

        var frame = Assert.Single(RpcFraming.DecodeAll(output.ToString()));
        Assert.Equal(1, frame.Id);
        Assert.Equal(Methods.ApprovalRequest, frame.Method);
        Assert.Contains("\"approvalId\":\"a_01\"", frame.Params!.Value.GetRawText());
        Assert.Contains("\"timeoutMs\":10000", frame.Params.Value.GetRawText());
        Assert.False(pending.IsCompleted);
    }

    [Fact]
    public async Task Подтверждение_ЗатемРешениеAllow()
    {
        var (outbound, _) = Create();
        var pending = outbound.RequestApprovalAsync(Request, Ct);

        Assert.True(outbound.HandleResponse(RpcMessage.Success(1, RpcMessage.NullValue)));
        Assert.False(pending.IsCompleted);

        Assert.True(outbound.ResolveApproval("a_01", ApprovalDecision.Allow));
        var outcome = await pending;
        Assert.Equal(ApprovalDecision.Allow, outcome.Decision);
        Assert.Null(outcome.Reason);
        Assert.Null(outcome.Error);

        // уже отвечен — второй respond не найдёт апрув
        Assert.False(outbound.ResolveApproval("a_01", ApprovalDecision.Deny));
    }

    [Fact]
    public async Task Таймаут_ОтказСПричинойTimeout()
    {
        var (outbound, _) = Create();
        var outcome = await outbound.RequestApprovalAsync(Request with { TimeoutMs = 50 }, Ct);
        Assert.Equal(ApprovalDecision.Deny, outcome.Decision);
        Assert.Equal(ApprovalReason.Timeout, outcome.Reason);
        Assert.False(outbound.ResolveApproval("a_01", ApprovalDecision.Allow));
    }

    [Fact]
    public async Task ОшибкаНаПодтверждение_ОтказСОшибкойОболочки()
    {
        var (outbound, _) = Create();
        var pending = outbound.RequestApprovalAsync(Request, Ct);
        Assert.True(outbound.HandleResponse(RpcMessage.Failure(1, RpcError.MethodNotFound(Methods.ApprovalRequest))));
        var outcome = await pending;
        Assert.Equal(ApprovalDecision.Deny, outcome.Decision);
        Assert.Equal((int)RpcErrorCode.MethodNotFound, outcome.Error!.Code);
    }

    [Fact]
    public void ОтветНаЧужойId_Игнорируется()
    {
        var (outbound, _) = Create();
        Assert.False(outbound.HandleResponse(RpcMessage.Success(99, RpcMessage.NullValue)));
    }

    [Fact]
    public async Task IdЗапросов_РастутПоОдному()
    {
        var (outbound, output) = Create();
        var first = outbound.RequestApprovalAsync(Request, Ct);
        var second = outbound.RequestApprovalAsync(Request with { ApprovalId = "a_02" }, Ct);
        Assert.Equal([1, 2], RpcFraming.DecodeAll(output.ToString()).Select(f => f.Id).ToArray());

        outbound.ResolveApproval("a_01", ApprovalDecision.Deny);
        outbound.ResolveApproval("a_02", ApprovalDecision.AllowForSession);
        Assert.Equal([ApprovalDecision.Deny, ApprovalDecision.AllowForSession], (await Task.WhenAll(first, second)).Select(o => o.Decision).ToArray());
    }

    [Fact]
    public async Task Уведомления_УходятСтрокойБезId()
    {
        var (outbound, output) = Create();
        var at = new DateTime(2026, 12, 21, 14, 0, 0, 123, DateTimeKind.Utc);

        await outbound.NotifySessionEventAsync(new TextDeltaEvent("s_7f3a", 12, at, "Привет, "), Ct);
        await outbound.NotifyInstallProgressAsync(new InstallProgressNotification("claude", InstallPhase.Download, 100, 200, "зеркало"), Ct);
        await outbound.NotifyLoginFinishedAsync(new LoginFinishedNotification("l_1", "claude", LoginOutcome.LoggedIn, "claude:oauth"), Ct);

        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse("""{"jsonrpc":"2.0","method":"session/event","params":{"kind":"textDelta","sessionId":"s_7f3a","seq":12,"at":"2026-12-21T14:00:00.123Z","text":"Привет, "}}"""),
            JsonNode.Parse(lines[0])), lines[0]);
        Assert.Contains("\"method\":\"harnesses/installProgress\"", lines[1]);
        Assert.Contains("\"phase\":\"download\"", lines[1]);
        Assert.Contains("\"method\":\"accounts/loginFinished\"", lines[2]);
        Assert.Contains("\"outcome\":\"loggedIn\"", lines[2]);
    }

    [Fact]
    public async Task Отмена_СнимаетОжидание()
    {
        var (outbound, _) = Create();
        using var cts = new CancellationTokenSource();
        var pending = outbound.RequestApprovalAsync(Request, cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }
}
