using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Tests.Host;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Сообщение, прерывание, закрытие, список; смерть процесса; фазы; «молчит»; конец работы супервизора.</summary>
public class SessionManagerTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Сообщение_ХодИдёт_SessionBusy_ПослеTurnEnd_УходитВАдаптер()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(prompt: "Привет", ct: Ct);

        var busy = await SessionAssert.ErrorOf(setup.Manager.SendMessageAsync(new(result.SessionId, "ещё"), Ct));
        Assert.Equal((int)RpcErrorCode.SessionBusy, busy.Code);

        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 10, StopReason.EndTurn));
        await setup.WaitForEventsAsync(2, Ct);
        Assert.Equal(SessionPhase.Idle, setup.Manager.List()[0].Phase);

        await setup.Manager.SendMessageAsync(new(result.SessionId, "второй ход"), Ct);
        Assert.Equal(new[] { "второй ход" }, adapter.Messages);
        Assert.Equal(SessionPhase.Running, setup.Manager.List()[0].Phase);
    }

    [Fact]
    public async Task Сообщение_Умершей_ProcessDied()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(ct: Ct);
        adapter.Die(7, "fatal");
        await setup.WaitForEventsAsync(3, Ct);

        var error = await SessionAssert.ErrorOf(setup.Manager.SendMessageAsync(new(result.SessionId, "x"), Ct));

        Assert.Equal((int)RpcErrorCode.ProcessDied, error.Code);
        var data = error.Data!.Value.GetRawText();
        Assert.Contains("\"exitCode\":7", data);
        Assert.Contains("\"stderrTail\":\"fatal\"", data);
        Assert.Empty(adapter.Messages);
    }

    [Fact]
    public async Task Прерывание_БезХодаНичего_СХодомУходитВАдаптер()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(ct: Ct);

        await setup.Manager.InterruptAsync(new(result.SessionId), Ct);
        Assert.Equal(0, adapter.Interruptions);

        await setup.Manager.SendMessageAsync(new(result.SessionId, "длинный ход"), Ct);
        await setup.Manager.InterruptAsync(new(result.SessionId), Ct);
        Assert.Equal(1, adapter.Interruptions);
    }

    [Fact]
    public async Task Прерывание_БезCapInterrupt_NotSupported()
    {
        var setup = new SessionsTestSetup(adapterFactory: () => new FakeHarnessAdapter { Capabilities = Capabilities.None });
        var (_, result) = await setup.StartAsync(ct: Ct);

        var error = await SessionAssert.ErrorOf(setup.Manager.InterruptAsync(new(result.SessionId), Ct));

        Assert.Equal((int)RpcErrorCode.NotSupported, error.Code);
        Assert.Contains("\"feature\":\"interrupt\"", error.Data!.Value.GetRawText());
    }

    [Fact]
    public async Task Прерывание_Умершей_ProcessDied()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(ct: Ct);
        adapter.Die();
        await setup.WaitForEventsAsync(3, Ct);

        var error = await SessionAssert.ErrorOf(setup.Manager.InterruptAsync(new(result.SessionId), Ct));

        Assert.Equal((int)RpcErrorCode.ProcessDied, error.Code);
    }

    [Fact]
    public async Task Закрытие_KillTree_СобытияУжеВКанале_СессииНетВСписке()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(ct: Ct);

        await setup.Manager.CloseAsync(new(result.SessionId), Ct);

        Assert.True(adapter.Disposed);
        var events = setup.Events();
        Assert.Equal(new[] { Kinds.ProcessState, Kinds.ProcessState, Kinds.SessionEnd }, events.Select(e => e.Kind).ToArray());
        var exited = events.OfType<ProcessStateEvent>().Last();
        Assert.Equal(ProcessState.Exited, exited.State);
        Assert.Equal("closed", exited.Reason);
        Assert.Equal(SessionEndReason.Closed, events.OfType<SessionEndEvent>().Single().Reason);
        Assert.Equal(new long[] { 1, 2, 3 }, events.Select(e => e.Seq).ToArray());
        Assert.Empty(setup.Manager.List());

        var again = await SessionAssert.ErrorOf(setup.Manager.CloseAsync(new(result.SessionId), Ct));
        Assert.Equal((int)RpcErrorCode.SessionNotFound, again.Code);
    }

    [Fact]
    public async Task СмертьПроцесса_ExitedВСпискеСКодомИХвостом_СобытияПоПорядку()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(prompt: "ход", ct: Ct);
        adapter.Emit(new TextDeltaEvent(result.SessionId, 0, default, "Готов"));
        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 5, StopReason.EndTurn));
        adapter.Die(1, "Error: boom");

        var events = await setup.WaitForEventsAsync(5, Ct);

        Assert.Equal(
            new[] { Kinds.ProcessState, Kinds.TextDelta, Kinds.TurnEnd, Kinds.ProcessState, Kinds.SessionEnd },
            events.Select(e => e.Kind).ToArray());
        Assert.Equal(new long[] { 1, 2, 3, 4, 5 }, events.Select(e => e.Seq).ToArray());
        Assert.All(events, e => Assert.Equal(result.SessionId, e.SessionId));

        var session = Assert.Single(setup.Manager.List());
        Assert.Equal(SessionPhase.Exited, session.Phase);
        Assert.Equal(SessionState.Exited, session.State);
        Assert.Equal(1, session.ExitCode);
        Assert.Equal("Error: boom", session.StderrTail);
        Assert.Equal("ProcessExited", session.EndReason);
        Assert.Null(session.Pid);
        Assert.True(adapter.Disposed); // насос освободил дескрипторы умершего процесса

        // умершая остаётся в списке, пока её не закрыли
        await setup.Manager.CloseAsync(new(result.SessionId), Ct);
        Assert.Empty(setup.Manager.List());
    }

    [Fact]
    public async Task Апрув_ФазаWaiting_ПоРешениюВозвратВХод()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(prompt: "ход", ct: Ct);
        var pending = new ApprovalEvent(result.SessionId, 0, default, "a_1", "Bash", HostTest.Element("""{"command":"x"}"""), "Запустить", ApprovalStatus.Pending);
        adapter.Emit(pending);
        await setup.WaitForEventsAsync(2, Ct);

        var waiting = setup.Manager.List()[0];
        Assert.Equal(SessionPhase.WaitingApproval, waiting.Phase);
        Assert.Equal(SessionState.Waiting, waiting.State);
        Assert.True(waiting.WaitingForApproval);
        Assert.True(waiting.TurnActive);

        adapter.Emit(pending with { Status = ApprovalStatus.Resolved, Decision = ApprovalDecision.Allow });
        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 1, StopReason.EndTurn));
        await setup.WaitForEventsAsync(4, Ct);
        var idle = setup.Manager.List()[0];
        Assert.Equal(SessionPhase.Idle, idle.Phase);
        Assert.False(idle.WaitingForApproval);
        Assert.False(idle.TurnActive);
    }

    [Fact]
    public async Task Молчит_ФлагПокаИдётХод_БезХодаНетВозраста()
    {
        var setup = new SessionsTestSetup(options: SessionsTestSetup.TestOptions with { SilentAfter = TimeSpan.FromMilliseconds(40) });
        var (adapter, result) = await setup.StartAsync(prompt: "ход", ct: Ct);

        await Task.Delay(80, Ct);
        var silent = setup.Manager.List()[0];
        Assert.True(silent.IsSilent);
        Assert.True(silent.SilentFor >= TimeSpan.FromMilliseconds(40));

        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 1, StopReason.EndTurn));
        await setup.WaitForEventsAsync(2, Ct);
        var idle = setup.Manager.List()[0];
        Assert.False(idle.IsSilent);
        Assert.Null(idle.SilentFor);
    }

    [Fact]
    public async Task КонецРаботыСупервизора_УбиваетВсеСессии()
    {
        var setup = new SessionsTestSetup();
        var (first, _) = await setup.StartAsync(ct: Ct);
        var (second, _) = await setup.StartAsync(ct: Ct);

        await setup.Manager.DisposeAsync();

        Assert.True(first.Disposed);
        Assert.True(second.Disposed);
        Assert.Empty(setup.Manager.List());
        Assert.Equal(2, setup.Events().OfType<SessionEndEvent>().Count());
    }
}
