using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Tests.Host;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Сообщение, прерывание, закрытие сессии через SessionManager.</summary>
public class SessionManagerTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>R0.4: реплика во время хода больше не <c>SESSION_BUSY</c> — она в очереди отправки и уходит харнесу после <c>turnEnd</c>.</summary>
    [Fact]
    public async Task Сообщение_ХодИдёт_ВОчереди_ПослеТurnEnd_УходитВАдаптер()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(prompt: "Привет", ct: Ct);

        await setup.Manager.SendMessageAsync(new(result.SessionId, "ещё"), Ct);
        Assert.Empty(adapter.Messages); // харнес её ещё не получил (промпт ушёл спекой запуска, не sendMessage)

        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 10, StopReason.EndTurn));
        await setup.WaitUntilAsync(() => adapter.Messages.Count == 1, Ct);
        adapter.Emit(new TextDeltaEvent(result.SessionId, 0, default, "ответ")); // ход по реплике из очереди пошёл
        var events = await setup.WaitForEventsAsync(5, Ct); // userMessage (промпт) + processState + turnEnd + userMessage (очередь) + textDelta
        Assert.Equal(new[] { "ещё" }, adapter.Messages);
        Assert.Equal(new[] { Kinds.UserMessage, Kinds.ProcessState, Kinds.TurnEnd, Kinds.UserMessage, Kinds.TextDelta }, events.Select(e => e.Kind).ToArray());
        Assert.Equal(SessionPhase.Running, setup.Manager.List()[0].Phase); // второй ход начался сам
    }

    [Fact]
    public async Task Сообщение_ВОчереди_КогдаХодСвободен_УходитСразу()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(ct: Ct);

        await setup.Manager.SendMessageAsync(new(result.SessionId, "первый"), Ct);
        Assert.Equal(new[] { "первый" }, adapter.Messages);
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

}
