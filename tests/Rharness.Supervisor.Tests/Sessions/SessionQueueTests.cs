using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Tests.Host;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>
/// R0.4, очередь реплик и Esc (features 1.18/1.19 — ответ владельца 6): реплика, отправленная во время хода, ждёт конца хода
/// в супервизоре (харнес её не получил); <c>session/interrupt</c> возвращает её уведомлением <c>session/userMessageReturned</c>
/// и харнесу не отправляет; реплика, уже ушедшая харнесу, не возвращается — только interrupt (как раньше).
/// </summary>
public class SessionQueueTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static Attachment Png() => new("shot.png", "image/png", 68, "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=", "docs/shot.png");

    /// <summary>Кадры <c>session/userMessageReturned</c> по порядку — тексты и вложения.</summary>
    private static List<UserMessageReturnedNotification> Returned(SessionsTestSetup setup) =>
        setup.Frames().Where(f => f.Method == Methods.SessionUserMessageReturned)
            .Select(f => f.Params!.Value.Deserialize(ProtocolJson.Wire.UserMessageReturnedNotification)!)
            .ToList();

    [Fact]
    public async Task РепликаВОчереди_Interrupt_ВернуласьУведомлением_АдаптеруНеУшла()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(prompt: "долгий ход", ct: Ct);

        await setup.Manager.SendMessageAsync(new(result.SessionId, "второе сообщение", [Png()]), Ct);
        await setup.Manager.SendMessageAsync(new(result.SessionId, "третье"), Ct);
        await setup.Manager.InterruptAsync(new(result.SessionId), Ct);

        Assert.Equal(1, adapter.Interruptions); // ход прерван
        var returned = Returned(setup);
        Assert.Equal(new[] { "второе сообщение", "третье" }, returned.Select(r => r.Text).ToArray());
        var first = returned[0].Attachments![0];
        Assert.Equal(("shot.png", "image/png", 68L, "docs/shot.png"), (first.Name, first.Mime, first.SizeBytes, first.Path));
        Assert.Null(returned[1].Attachments);
        Assert.All(returned, r => Assert.Equal(result.SessionId, r.SessionId));

        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 10, StopReason.Interrupted));
        await setup.WaitForEventsAsync(3, Ct); // userMessage (промпт) + processState + turnEnd
        Assert.Empty(adapter.Messages); // очередь пуста — после прерывания харнес ничего не получил
        Assert.Equal(new[] { "долгий ход" }, setup.Events().OfType<UserMessageEvent>().Select(e => e.Text).ToArray()); // и в транскрипте их нет
        Assert.Equal(SessionPhase.Idle, setup.Manager.List()[0].Phase);
    }

    [Fact]
    public async Task ПослеПрерванногоХода_НовоеСообщение_УходитНормально()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(prompt: "ход", ct: Ct);
        await setup.Manager.SendMessageAsync(new(result.SessionId, "в очереди"), Ct);

        await setup.Manager.InterruptAsync(new(result.SessionId), Ct);
        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 10, StopReason.Interrupted));
        await setup.WaitForEventsAsync(3, Ct);
        Assert.Equal(SessionPhase.Idle, setup.Manager.List()[0].Phase);

        await setup.Manager.SendMessageAsync(new(result.SessionId, "после прерывания"), Ct);
        Assert.Equal(new[] { "после прерывания" }, adapter.Messages);
        adapter.Emit(new TextDeltaEvent(result.SessionId, 0, default, "ок")); // первый事件 нового хода — перед ним реплика
        var events = await setup.WaitForEventsAsync(5, Ct);
        Assert.Equal(new[] { Kinds.UserMessage, Kinds.ProcessState, Kinds.TurnEnd, Kinds.UserMessage, Kinds.TextDelta }, events.Select(e => e.Kind).ToArray());
        Assert.Equal(new long[] { 1, 2, 3, 4, 5 }, events.Select(e => e.Seq).ToArray());
    }

    [Fact]
    public async Task Очередь_НасосОтправляетПослеTurnEnd_РепликаВТранскриптеПередНовымХодом()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(prompt: "первый", ct: Ct);
        await setup.Manager.SendMessageAsync(new(result.SessionId, "второй", [Png()]), Ct);

        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 10, StopReason.EndTurn));
        await setup.WaitUntilAsync(() => adapter.Messages.Count == 1, Ct);
        adapter.Emit(new TextDeltaEvent(result.SessionId, 0, default, "ответ")); // ход по реплике из очереди начался
        var events = await setup.WaitForEventsAsync(5, Ct);

        Assert.Equal(new[] { Kinds.UserMessage, Kinds.ProcessState, Kinds.TurnEnd, Kinds.UserMessage, Kinds.TextDelta }, events.Select(e => e.Kind).ToArray());
        Assert.Equal(new long[] { 1, 2, 3, 4, 5 }, events.Select(e => e.Seq).ToArray());
        var second = events.OfType<UserMessageEvent>().Last();
        Assert.Equal(("второй", "shot.png"), (second.Text, second.Attachments![0].Name));
        Assert.Equal("shot.png", adapter.Inputs[0].Attachments![0].Name);
        Assert.Equal(SessionPhase.Running, setup.Manager.List()[0].Phase);
        Assert.Empty(Returned(setup));
    }

    [Fact]
    public async Task Очередь_ХарнесУмер_РепликиВернулисьДоСобытийСмерти()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(prompt: "ход", ct: Ct);
        await setup.Manager.SendMessageAsync(new(result.SessionId, "не успело"), Ct);

        adapter.Die(7, "fatal");
        await setup.WaitForEventsAsync(4, Ct); // userMessage + processState running + processState exited + sessionEnd

        var methods = setup.Frames().Select(f => f.Method != Methods.SessionEvent ? f.Method! : "event:" + f.Params!.Value.Deserialize(ProtocolJson.Wire.SessionEvent)!.Kind).ToArray();
        Assert.Equal(new[] { "event:userMessage", "event:processState", Methods.SessionUserMessageReturned, "event:processState", "event:sessionEnd" }, methods);
        Assert.Equal("не успело", Returned(setup).Single().Text);
    }

    [Fact]
    public async Task Interrupt_БезОчереди_УведомленияНет()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(prompt: "ход", ct: Ct);

        await setup.Manager.InterruptAsync(new(result.SessionId), Ct);

        Assert.Equal(1, adapter.Interruptions);
        Assert.Empty(Returned(setup));
    }

    [Fact]
    public async Task Очередь_НесколькоСообщений_ОдноНаХод()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(prompt: "ход", ct: Ct);
        await setup.Manager.SendMessageAsync(new(result.SessionId, "A"), Ct);
        await setup.Manager.SendMessageAsync(new(result.SessionId, "B"), Ct);

        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 10, StopReason.EndTurn));
        await setup.WaitUntilAsync(() => adapter.Messages.Count == 1, Ct);
        await Task.Delay(50, Ct);
        Assert.Equal(new[] { "A" }, adapter.Messages); // B ждёт конца хода по A

        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 10, StopReason.EndTurn));
        await setup.WaitUntilAsync(() => adapter.Messages.Count == 2, Ct);
        Assert.Equal(new[] { "A", "B" }, adapter.Messages);
    }
}
