using Rharness.Protocol;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Жизненный цикл: смерть процесса (exited в списке), фазы апрува, «молчит», ожидающий апрув не блокирует насос, конец работы супервизора.</summary>
public class SessionLifecycleTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task СмертьПроцесса_ExitedВСпискеСКодомИХвостом_СобытияПоПорядку()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(prompt: "ход", ct: Ct);
        adapter.Emit(new TextDeltaEvent(result.SessionId, 0, default, "Готов"));
        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 5, StopReason.EndTurn));
        adapter.Die(1, "Error: boom");

        var events = await setup.WaitForEventsAsync(6, Ct);

        Assert.Equal(
            new[] { Kinds.UserMessage, Kinds.ProcessState, Kinds.TextDelta, Kinds.TurnEnd, Kinds.ProcessState, Kinds.SessionEnd },
            events.Select(e => e.Kind).ToArray());
        Assert.Equal(new long[] { 1, 2, 3, 4, 5, 6 }, events.Select(e => e.Seq).ToArray());
        Assert.All(events, e => Assert.Equal(result.SessionId, e.SessionId));

        var session = Assert.Single(setup.Manager.List());
        Assert.Equal(SessionPhase.Exited, session.Phase);
        Assert.Equal(SessionState.Exited, session.State);
        Assert.Equal(1, session.ExitCode);
        Assert.Equal("Error: boom", session.StderrTail);
        Assert.Equal(SessionEndReason.ProcessExited, session.EndReason);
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
        var pending = SessionsTestSetup.Approval(result.SessionId, "a_1", "Bash", ApprovalStatus.Pending);
        adapter.Emit(pending);
        await setup.WaitForEventsAsync(3, Ct); // userMessage + processState + pending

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

        // не по таймеру, а до состояния: processState(running) приходит асинхронно и сдвигает «последнее событие» — фиксированные
        // 80 мс мигали под нагрузкой (последнее событие на 50-й мс → молчун ещё не наступил)
        await setup.WaitUntilAsync(() => setup.Manager.List()[0].IsSilent, Ct);
        Assert.True(setup.Manager.List()[0].SilentFor >= TimeSpan.FromMilliseconds(40));

        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 1, StopReason.EndTurn));
        await setup.WaitForEventsAsync(3, Ct); // userMessage + processState + turnEnd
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

    [Fact]
    public async Task ОжидающийАпрувНеБлокируетНасос_СобытияИдутДальше()
    {
        // таймаут апрува длинный: если насос ждёт решения, текст за апрувом не дойдёт за 5 с ожидания
        var setup = new SessionsTestSetup(options: SessionsTestSetup.TestOptions with { ApprovalTimeoutMs = 60_000 });
        var (adapter, result) = await setup.StartAsync(prompt: "ход", ct: Ct);

        adapter.Emit(SessionsTestSetup.Approval(result.SessionId, "a_1", "Bash", ApprovalStatus.Pending));
        await SessionAssert.WaitForRequestAsync(setup, 1, Ct);
        adapter.Emit(new TextDeltaEvent(result.SessionId, 0, default, "работаю дальше"));

        var events = await setup.WaitForEventsAsync(4, Ct);
        Assert.Equal(new[] { Kinds.UserMessage, Kinds.ProcessState, Kinds.Approval, Kinds.TextDelta }, events.Select(e => e.Kind).ToArray());
        Assert.Equal(SessionPhase.WaitingApproval, setup.Manager.List()[0].Phase);
        Assert.True(setup.Manager.Broker.IsPending("a_1"));

        await setup.Manager.CloseAsync(new SessionCloseParams(result.SessionId), Ct);
        Assert.False(setup.Manager.Broker.IsPending("a_1"));
    }
}
