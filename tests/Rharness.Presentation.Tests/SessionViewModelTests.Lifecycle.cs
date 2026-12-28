using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Сессия: прерывание, процесс умер → карточка и перезапуск, правка на лету, события только через диспетчер.</summary>
public partial class SessionViewModelTests
{
    private static async Task<SessionViewModel> StartedAsync(FakeSupervisor supervisor, AppViewModel app)
    {
        var session = PresentationTest.Draft(app.Shell!);
        session.Composer.Text = "Привет";
        await session.SendCommand.ExecuteAsync();
        supervisor.Event("s_1", 2, "textDelta", """{"text":"Работаю"}""");
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.True(session.IsRunning);
        return session;
    }

    [Fact]
    public async Task Прервать_УходитInterrupt_TurnEndInterruptedЗакрываетХод()
    {
        await using var supervisor = Supervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var session = await StartedAsync(supervisor, app);

        Assert.True(session.InterruptCommand.CanExecute);
        await session.InterruptCommand.ExecuteAsync();
        var interrupt = PresentationTest.Params(supervisor.Request(Methods.SessionInterrupt), ProtocolJson.Wire.SessionInterruptParams);
        Assert.Equal("s_1", interrupt.SessionId);

        supervisor.Event("s_1", 3, "turnEnd", """{"durationMs":5000,"stopReason":"interrupted"}""");
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.False(session.IsRunning);
        Assert.False(session.InterruptCommand.CanExecute);
        var summary = Assert.IsType<TurnSummaryItem>(session.Transcript[^1]);
        Assert.Equal((StopReason.Interrupted, "прервано"), (summary.StopReason, summary.StopReasonText));
    }

    [Fact]
    public async Task ПроцессУмер_КарточкаОшибкиВТранскрипте_ПерезапускСтартуетНовуюСессию()
    {
        await using var supervisor = Supervisor(startResult: call => call == 0 ? StartS1 : StartS2);
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var session = await StartedAsync(supervisor, app);

        supervisor.Event("s_1", 3, "processState", """{"state":"exited","exitCode":1,"reason":"crash","stderrTail":"…последние 4 КБ…"}""");
        supervisor.Event("s_1", 4, "sessionEnd", """{"reason":"processExited"}""");
        await PresentationTest.BarrierAsync(app.Client!);

        var card = Assert.Single(session.Transcript.OfType<ProcessExitedItem>());
        Assert.Equal((1, "crash", "…последние 4 КБ…"), (card.ExitCode, card.Reason, card.StderrTail));
        Assert.Equal("Процесс харнеса умер (код 1) — crash", card.Title);
        Assert.False(session.Panels.Process.IsRunning);
        Assert.Equal("Умер · код 1 — crash", session.Panels.Process.StatusText);
        Assert.True(session.HasEnded);
        Assert.Equal(SessionState.Exited, session.State);
        Assert.False(session.SendCommand.CanExecute); // PROCESS_DIED не ждём — просим перезапустить
        Assert.True(session.RestartCommand.CanExecute);

        await session.RestartCommand.ExecuteAsync();
        Assert.Equal("s_2", session.SessionId);
        Assert.Equal(2, supervisor.Count(Methods.SessionStart));
        Assert.Equal(0, supervisor.Count(Methods.SessionClose)); // старая уже мертва — close не шлём
        Assert.DoesNotContain("prompt", supervisor.Requests.Where(r => r.Method == Methods.SessionStart).Last().Params!.Value.GetRawText());
        Assert.Empty(session.Transcript); // чистый контекст — история не переносится (resume нет)
        Assert.False(session.HasEnded);
        Assert.Null(session.Panels.Process.IsRunning);
        Assert.Equal(@"C:\work\app", session.ProjectPath); // та же спека, чипы закреплены
        var row = Assert.Single(Assert.Single(app.Shell!.Projects).Sessions);
        Assert.Equal(("s_2", SessionState.Idle), (row.SessionId, row.State));
    }

    [Fact]
    public async Task ПравкаНаЛету_ПрерываетХодИОтправляетНовыйТекст()
    {
        await using var supervisor = Supervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var session = await StartedAsync(supervisor, app);

        session.Composer.Text = "Стоп, иначе";
        Assert.True(session.EditOnTheFlyCommand.CanExecute);
        var editing = session.EditOnTheFlyCommand.ExecuteAsync();
        supervisor.Event("s_1", 3, "turnEnd", """{"durationMs":1000,"stopReason":"interrupted"}""");
        await editing;

        Assert.Equal(1, supervisor.Count(Methods.SessionInterrupt));
        var sent = PresentationTest.Params(supervisor.Request(Methods.SessionSendMessage), ProtocolJson.Wire.SessionSendMessageParams);
        Assert.Equal("Стоп, иначе", sent.Text);
        Assert.Equal(["Привет", "Стоп, иначе"], session.Transcript.OfType<UserMessageItem>().Select(item => item.Text).ToArray());
        Assert.Equal(string.Empty, session.Composer.Text);
        Assert.Null(session.Composer.Error);
    }

    [Fact]
    public async Task ОтправкаНеПрошла_СообщениеСнимаетсяТекстВозвращаетсяОшибкаТекстом()
    {
        await using var supervisor = Supervisor();
        supervisor.On(Methods.SessionSendMessage, request => FakeSupervisor.Fail(request, (int)RpcErrorCode.SessionBusy, "session busy"));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var session = await StartedAsync(supervisor, app);
        var before = session.Transcript.Count;

        session.Composer.Text = "Ещё";
        await session.SendCommand.ExecuteAsync();

        Assert.Equal(before, session.Transcript.Count);
        Assert.Equal("Ещё", session.Composer.Text);
        Assert.Equal("Предыдущий ход ещё идёт.", session.Composer.Error);
        Assert.True(session.IsRunning); // R0.4: первый ход ещё идёт — «работает» не сбрасывается ошибкой второй реплики

        supervisor.Event("s_1", 3, "turnEnd", """{"durationMs":10,"stopReason":"endTurn"}""");
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.False(session.IsRunning);
    }

    [Fact]
    public async Task СобытияИдутТолькоЧерезДиспетчер()
    {
        var dispatcher = new QueuedDispatcher();
        await using var supervisor = Supervisor();
        await using var app = new AppViewModel(new FakeSupervisorFactory(supervisor), dispatcher);
        await app.ConnectAsync(PresentationTest.Ct);
        Assert.Equal(ConnectionState.Connecting, app.ConnectionState); // Attach ещё в очереди UI-потока
        dispatcher.Drain();
        Assert.Equal(ConnectionState.Connected, app.ConnectionState);

        var session = PresentationTest.Draft(app.Shell!);
        session.Composer.Text = "Привет";
        await session.SendCommand.ExecuteAsync();
        dispatcher.Drain();
        Assert.Equal("s_1", session.SessionId);

        supervisor.Event("s_1", 2, "textDelta", """{"text":"Привет"}""");
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.DoesNotContain(session.Transcript, item => item is AssistantTextItem); // событие ждёт в очереди
        dispatcher.Drain();
        Assert.Equal("Привет", Assert.Single(session.Transcript.OfType<AssistantTextItem>()).Text);
    }
}
