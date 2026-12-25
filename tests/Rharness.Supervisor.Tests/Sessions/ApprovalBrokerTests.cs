using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Апрувы конец-в-конец через SessionManager: pending → approval/request → respond → адаптер; таймаут; allowForSession; interrupt.</summary>
public class ApprovalBrokerTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static async Task<RpcMessage> WaitForRequestAsync(SessionsTestSetup setup, int count)
    {
        await setup.WaitUntilAsync(() => setup.Requests().Count >= count, Ct);
        return setup.Requests()[count - 1];
    }

    [Fact]
    public async Task ОжидающийАпрувНеБлокируетНасос_СобытияИдутДальше()
    {
        // таймаут апрува длинный: если насос ждёт решения, текст за апрувом не дойдёт за 5 с ожидания
        var setup = new SessionsTestSetup(options: SessionsTestSetup.TestOptions with { ApprovalTimeoutMs = 60_000 });
        var (adapter, result) = await setup.StartAsync(prompt: "ход", ct: Ct);

        adapter.Emit(SessionsTestSetup.Approval(result.SessionId, "a_1", "Bash", ApprovalStatus.Pending));
        await WaitForRequestAsync(setup, 1);
        adapter.Emit(new TextDeltaEvent(result.SessionId, 0, default, "работаю дальше"));

        var events = await setup.WaitForEventsAsync(3, Ct);
        Assert.Equal(new[] { Kinds.ProcessState, Kinds.Approval, Kinds.TextDelta }, events.Select(e => e.Kind).ToArray());
        Assert.Equal(SessionPhase.WaitingApproval, setup.Manager.List()[0].Phase);
        Assert.True(setup.Manager.Broker.IsPending("a_1"));

        await setup.Manager.CloseAsync(new SessionCloseParams(result.SessionId), Ct);
        Assert.False(setup.Manager.Broker.IsPending("a_1"));
    }

    [Fact]
    public async Task Pending_ЗапросОболочке_RespondAllow_АдаптерПолучилAllow_ФазаВернулась()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(prompt: "ход", ct: Ct);

        adapter.Emit(SessionsTestSetup.Approval(result.SessionId, "a_1", "Bash", ApprovalStatus.Pending));
        var request = await WaitForRequestAsync(setup, 1);

        Assert.Equal(Methods.ApprovalRequest, request.Method);
        var parms = request.Params!.Value.Deserialize(ProtocolJson.Wire.ApprovalRequestParams)!;
        Assert.Equal("a_1", parms.ApprovalId);
        Assert.Equal(result.SessionId, parms.SessionId);
        Assert.Equal("Bash", parms.Tool);
        Assert.Equal("Запустить команду: dotnet test", parms.Description);
        Assert.Equal(SessionsTestSetup.TestOptions.ApprovalTimeoutMs, parms.TimeoutMs);
        Assert.Equal(SessionPhase.WaitingApproval, setup.Manager.List()[0].Phase);

        await setup.Manager.ResolveApprovalAsync(new ApprovalRespondParams("a_1", ApprovalDecision.Allow), Ct);
        await setup.WaitUntilAsync(() => setup.Events().Count >= 3, Ct);

        Assert.Equal(new[] { ("a_1", ApprovalDecision.Allow) }, adapter.Responses);
        var resolved = (ApprovalEvent)setup.Events()[2];
        Assert.Equal(ApprovalStatus.Resolved, resolved.Status);
        Assert.Equal(ApprovalDecision.Allow, resolved.Decision);
        Assert.Null(resolved.Reason);
        Assert.Equal(SessionPhase.Running, setup.Manager.List()[0].Phase);

        // повторный respond — апрув уже закрыт
        var again = await SessionAssert.ErrorOf(setup.Manager.ResolveApprovalAsync(new ApprovalRespondParams("a_1", ApprovalDecision.Deny), Ct));
        Assert.Equal((int)RpcErrorCode.ApprovalNotFound, again.Code);
    }

    [Fact]
    public async Task Таймаут_DenyСПричинойTimeout_ПозднийRespond_Expired()
    {
        var setup = new SessionsTestSetup(options: SessionsTestSetup.TestOptions with { ApprovalTimeoutMs = 100 });
        var (adapter, result) = await setup.StartAsync(prompt: "ход", ct: Ct);

        adapter.Emit(SessionsTestSetup.Approval(result.SessionId, "a_1", "Bash", ApprovalStatus.Pending));
        await WaitForRequestAsync(setup, 1);
        await setup.WaitUntilAsync(() => setup.Events().Count >= 3, Ct);

        Assert.Equal(new[] { ("a_1", ApprovalDecision.Deny) }, adapter.Responses);
        var resolved = (ApprovalEvent)setup.Events()[2];
        Assert.Equal(ApprovalDecision.Deny, resolved.Decision);
        Assert.Equal(ApprovalReason.Timeout, resolved.Reason);

        var late = await SessionAssert.ErrorOf(setup.Manager.ResolveApprovalAsync(new ApprovalRespondParams("a_1", ApprovalDecision.Allow), Ct));
        Assert.Equal((int)RpcErrorCode.ApprovalExpired, late.Code);
        Assert.Contains("\"decision\":\"deny\"", late.Data!.Value.GetRawText());
    }

    [Fact]
    public async Task ОшибкаОболочкиНаПодтверждение_DenyАдаптеру()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(prompt: "ход", ct: Ct);

        adapter.Emit(SessionsTestSetup.Approval(result.SessionId, "a_1", "Bash", ApprovalStatus.Pending));
        var request = await WaitForRequestAsync(setup, 1);
        Assert.True(setup.Outbound.HandleResponse(RpcMessage.Failure(request.Id!.Value, RpcError.MethodNotFound(Methods.ApprovalRequest))));
        await setup.WaitUntilAsync(() => adapter.Responses.Count == 1, Ct);

        Assert.Equal(ApprovalDecision.Deny, adapter.Responses[0].Decision);
    }

    [Fact]
    public async Task AllowForSession_ТотЖеИнструментБольшеНеСпрашиваем_ДругойСпрашиваем()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(prompt: "ход", ct: Ct);

        adapter.Emit(SessionsTestSetup.Approval(result.SessionId, "a_1", "Bash", ApprovalStatus.Pending));
        await WaitForRequestAsync(setup, 1);
        await setup.Manager.ResolveApprovalAsync(new ApprovalRespondParams("a_1", ApprovalDecision.AllowForSession), Ct);
        await setup.WaitUntilAsync(() => adapter.Responses.Count == 1, Ct);

        adapter.Emit(SessionsTestSetup.Approval(result.SessionId, "a_2", "Bash", ApprovalStatus.Pending));
        await setup.WaitUntilAsync(() => adapter.Responses.Count == 2, Ct);
        Assert.Single(setup.Requests()); // второго запроса не было
        Assert.Equal(ApprovalDecision.AllowForSession, adapter.Responses[1].Decision);

        adapter.Emit(SessionsTestSetup.Approval(result.SessionId, "a_3", "Edit", ApprovalStatus.Pending));
        var third = await WaitForRequestAsync(setup, 2);
        Assert.Contains("\"approvalId\":\"a_3\"", third.Params!.Value.GetRawText());
    }

    [Fact]
    public async Task ХарнесЗакрылАпрувСам_ОжиданиеСнято_RespondNotFound()
    {
        var setup = new SessionsTestSetup(options: SessionsTestSetup.TestOptions with { ApprovalTimeoutMs = 10_000 });
        var (adapter, result) = await setup.StartAsync(prompt: "ход", ct: Ct);

        adapter.Emit(SessionsTestSetup.Approval(result.SessionId, "a_1", "Bash", ApprovalStatus.Pending));
        await WaitForRequestAsync(setup, 1);

        // interrupt в харнесе: адаптер закрывает апрув без решения
        adapter.Emit(SessionsTestSetup.Approval(result.SessionId, "a_1", "Bash", ApprovalStatus.Resolved, reason: ApprovalReason.Interrupted));
        await setup.WaitUntilAsync(() => setup.Events().Count >= 3, Ct);

        var error = await SessionAssert.ErrorOf(setup.Manager.ResolveApprovalAsync(new ApprovalRespondParams("a_1", ApprovalDecision.Allow), Ct));
        Assert.Equal((int)RpcErrorCode.ApprovalNotFound, error.Code);
        Assert.Empty(adapter.Responses);
        Assert.False(setup.Manager.Broker.IsPending("a_1"));
    }

    [Fact]
    public async Task ЗакрытиеСессии_СнимаетОжидающийАпрув()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(prompt: "ход", ct: Ct);
        adapter.Emit(SessionsTestSetup.Approval(result.SessionId, "a_1", "Bash", ApprovalStatus.Pending));
        await WaitForRequestAsync(setup, 1);

        await setup.Manager.CloseAsync(new SessionCloseParams(result.SessionId), Ct);

        var error = await SessionAssert.ErrorOf(setup.Manager.ResolveApprovalAsync(new ApprovalRespondParams("a_1", ApprovalDecision.Allow), Ct));
        Assert.Equal((int)RpcErrorCode.ApprovalNotFound, error.Code);
        Assert.Empty(adapter.Responses);
        Assert.False(setup.Manager.Broker.IsPending("a_1"));
    }
}
