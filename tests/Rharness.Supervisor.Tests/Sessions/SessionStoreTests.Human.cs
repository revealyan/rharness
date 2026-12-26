using Rharness.Protocol;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>R0.3b: реплики человека в транскрипте — промпт запуска и <c>sendMessage</c> уходят в базу и в канал событием
/// <c>userMessage</c> перед первым событием хода, общая нумерация <c>seq</c> без пропусков; не ушедшее в харнес сообщение
/// в транскрипт не попадает; история прошлой сессии отдаёт реплики на месте.</summary>
public partial class SessionStoreTests
{
    [Fact]
    public async Task ПромптЗапуска_ПервоеСобытиеUserMessage_ДалееСобытияХарнесаБезПропусков()
    {
        using var test = Open();
        var (adapter, result) = await test.Setup.StartAsync(prompt: "Сколько задач ты создавал?", ct: Ct);
        adapter.Emit(new TextDeltaEvent(result.SessionId, 0, default, "Три"));
        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 5, StopReason.EndTurn));
        var channel = await test.Setup.WaitForEventsAsync(4, Ct);

        var stored = test.Store.Events(result.SessionId, 0, 100);
        Assert.Equal(channel.Select(e => (e.Seq, e.Kind)), stored.Select(e => (e.Seq, e.Kind)));
        Assert.Equal(new long[] { 1, 2, 3, 4 }, channel.Select(e => e.Seq).ToArray()); // насос перенумеровал: реплика — 1, processState фейка — 2
        var first = Assert.IsType<UserMessageEvent>(channel[0]);
        Assert.Equal("Сколько задач ты создавал?", first.Text);
        Assert.Equal(Kinds.UserMessage, stored[0].Kind);
        Assert.Contains("\"kind\":\"userMessage\"", stored[0].Json);
        Assert.Equal(SessionState.Idle, test.Store.Find(result.SessionId)!.State);
    }

    [Fact]
    public async Task SendMessage_РепликаПередПервымСобытиемХода_ВБазеИВИстории()
    {
        using var test = Open();
        var (adapter, result) = await test.Setup.StartAsync(ct: Ct); // без промпта
        await test.Setup.WaitForEventsAsync(1, Ct);

        await test.Setup.Manager.SendMessageAsync(new(result.SessionId, "Что я спрашивал?"), Ct);
        adapter.Emit(new TextDeltaEvent(result.SessionId, 0, default, "Ничего"));
        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 7, StopReason.EndTurn));
        await test.Setup.WaitForEventsAsync(4, Ct);

        var history = await test.Setup.Manager.HistoryAsync(new(result.SessionId), Ct);
        Assert.Equal(new[] { Kinds.ProcessState, Kinds.UserMessage, Kinds.TextDelta, Kinds.TurnEnd }, history.Events.Select(e => e.Kind).ToArray());
        Assert.Equal(new long[] { 1, 2, 3, 4 }, history.Events.Select(e => e.Seq).ToArray());
        Assert.Equal("Что я спрашивал?", Assert.IsType<UserMessageEvent>(history.Events[1]).Text);
        Assert.Equal("Что я спрашивал?", test.Store.Find(result.SessionId)!.Title); // имя — из первого сообщения, как раньше
    }

    [Fact]
    public async Task СообщениеНеУшло_РепликаСнята_ХодОтменён()
    {
        using var test = Open(() => new FakeHarnessAdapter { ThrowOnSend = new InvalidOperationException("stdin закрыт") });
        var (adapter, result) = await test.Setup.StartAsync(ct: Ct);
        await test.Setup.WaitForEventsAsync(1, Ct);

        await Assert.ThrowsAsync<InvalidOperationException>(() => test.Setup.Manager.SendMessageAsync(new(result.SessionId, "потеряно"), Ct));
        adapter.ThrowOnSend = null;
        await test.Setup.Manager.SendMessageAsync(new(result.SessionId, "дошло"), Ct);
        adapter.Emit(new TextDeltaEvent(result.SessionId, 0, default, "ок"));
        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 1, StopReason.EndTurn));
        var events = await test.Setup.WaitForEventsAsync(4, Ct);

        Assert.Equal(new[] { Kinds.ProcessState, Kinds.UserMessage, Kinds.TextDelta, Kinds.TurnEnd }, events.Select(e => e.Kind).ToArray());
        Assert.Equal("дошло", events.OfType<UserMessageEvent>().Single().Text);
        Assert.Equal(SessionState.Idle, test.Store.Find(result.SessionId)!.State);
    }
}
