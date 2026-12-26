using Rharness.Protocol;
using Rharness.Presentation.Session;

namespace Rharness.Presentation.Tests;

/// <summary>
/// R0.3b: реплики человека в транскрипте. Живое <c>userMessage</c> — эхо локального сообщения (оболочка ставит его при
/// отправке): не дублирует, но номер <c>seq</c> занимает; без ждущей локальной реплики — рисуется (реплика извне); из истории
/// <c>userMessage</c> рисуется на своём месте — импортированная сессия (state exited, source imported, без endReason)
/// открывается как закрытая: писать нельзя, продолжить можно.
/// </summary>
public partial class SessionViewModelTests
{
    [Fact]
    public async Task ЖивоеUserMessage_НеДублируетЛокальноеСообщение_SeqЗанят()
    {
        await using var supervisor = Supervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var session = PresentationTest.Draft(app.Shell!);
        session.Composer.Text = "Привет";
        await session.SendCommand.ExecuteAsync();

        supervisor.Event("s_1", 1, Kinds.UserMessage, """{"text":"Привет"}"""); // супервизор записал реплику в транскрипт
        supervisor.Event("s_1", 2, Kinds.TextDelta, """{"text":"Привет, мир"}""");
        supervisor.Event("s_1", 3, Kinds.TurnEnd, """{"durationMs":10,"stopReason":"endTurn"}""");
        await PresentationTest.UntilAsync(() => session.Transcript.Count >= 3);

        Assert.Equal([typeof(UserMessageItem), typeof(AssistantTextItem), typeof(TurnSummaryItem)], session.Transcript.Select(i => i.GetType()).ToArray());
        Assert.Single(session.Transcript.OfType<UserMessageItem>());
        Assert.Equal("Привет, мир", ((AssistantTextItem)session.Transcript[1]).Text);
        Assert.False(session.IsRunning);
    }

    [Fact]
    public async Task ЖивоеСообщениеSend_РепликаИПоследующийUserMessage_Одна()
    {
        await using var supervisor = Supervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var session = PresentationTest.Draft(app.Shell!);
        session.Composer.Text = "Первый";
        await session.SendCommand.ExecuteAsync();
        supervisor.Event("s_1", 1, Kinds.UserMessage, """{"text":"Первый"}""");
        supervisor.Event("s_1", 2, Kinds.TurnEnd, """{"durationMs":10,"stopReason":"endTurn"}""");
        await PresentationTest.UntilAsync(() => session.Transcript.OfType<TurnSummaryItem>().Any());

        session.Composer.Text = "Второй";
        await session.SendCommand.ExecuteAsync();
        supervisor.Event("s_1", 3, Kinds.UserMessage, """{"text":"Второй"}""");
        supervisor.Event("s_1", 4, Kinds.TextDelta, """{"text":"ответ"}""");
        supervisor.Event("s_1", 5, Kinds.TurnEnd, """{"durationMs":10,"stopReason":"endTurn"}""");
        await PresentationTest.UntilAsync(() => session.Transcript.OfType<TurnSummaryItem>().Count() >= 2);

        Assert.Equal(["Первый", "Второй"], session.Transcript.OfType<UserMessageItem>().Select(i => i.Text).ToArray());
        Assert.Equal(1, supervisor.Count(Methods.SessionSendMessage)); // первый ход ушёл как session/start с промптом, второй — sendMessage
    }

    [Fact]
    public async Task ЖивоеUserMessage_БезЛокальнойРеплики_Рисуется()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.SessionList, """{"sessions":[{"sessionId":"s_7","harness":"claude","accountId":"a","projectPath":"C:\\work\\app","model":"m","state":"idle","waitingForApproval":false,"createdAt":"2026-12-25T09:05:00Z","lastEventAt":null}]}""");
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var session = shell.Open(shell.Projects.SelectMany(group => group.Sessions).Single());
        supervisor.Event("s_7", 5, Kinds.UserMessage, """{"text":"Из другого клиента"}"""); // реплика не наша — локальной ждущей нет
        supervisor.Event("s_7", 6, Kinds.TextDelta, """{"text":"ответ"}""");
        supervisor.Event("s_7", 7, Kinds.TurnEnd, """{"durationMs":10,"stopReason":"endTurn"}""");
        await PresentationTest.UntilAsync(() => session.Transcript.OfType<TurnSummaryItem>().Any());

        Assert.Equal(["Из другого клиента"], session.Transcript.OfType<UserMessageItem>().Select(i => i.Text).ToArray());
    }

    [Fact]
    public async Task ИмпортированнаяИстория_РепликиИОтветыНаМесте_СостояниеЗакрытая()
    {
        const string list =
            """{"sessions":[{"sessionId":"s_imp","harness":"claude","accountId":"","projectPath":"C:\\work\\app","model":"sonnet","state":"exited","waitingForApproval":false,"createdAt":"2026-12-20T10:00:00.000Z","lastEventAt":"2026-12-20T10:00:12.000Z","title":"Ручное имя","source":"imported"}]}""";
        var history = $$"""{"events":[{{PresentationTest.EventParams("s_imp", 1, Kinds.UserMessage, """{"text":"Собери проект"}""")}},{{PresentationTest.EventParams("s_imp", 2, Kinds.TextDelta, """{"text":"Запускаю сборку"}""")}},{{PresentationTest.EventParams("s_imp", 3, Kinds.ToolStart, """{"toolCallId":"tc_1","name":"Bash","input":{"command":"dotnet build"}}""")}},{{PresentationTest.EventParams("s_imp", 4, Kinds.ToolEnd, """{"toolCallId":"tc_1","output":"Build succeeded","isError":false,"durationMs":4000,"exitCode":0}""")}},{{PresentationTest.EventParams("s_imp", 5, Kinds.TextDelta, """{"text":"Готово"}""")}},{{PresentationTest.EventParams("s_imp", 6, Kinds.TurnEnd, """{"durationMs":12000,"stopReason":"endTurn"}""")}}],"nextAfterSeq":null}""";
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.SessionList, list);
            s.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeInstalled);
            s.On(Methods.AccountsList, """{"accounts":[]}""");
            s.On(Methods.SessionHistory, request => FakeSupervisor.Ok(request, history));
            s.On(Methods.SessionStart, """{"sessionId":"s_new","model":"m","cwd":"C:\\work\\app","permissionMode":"default","capabilities":["resume"]}""");
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;

        var session = shell.Open(shell.Projects.SelectMany(g => g.Sessions).Single(s => s.SessionId == "s_imp"));
        await PresentationTest.UntilAsync(() => session.HistoryLoaded);

        Assert.Equal(
            [typeof(UserMessageItem), typeof(AssistantTextItem), typeof(ToolGroupItem), typeof(AssistantTextItem), typeof(TurnSummaryItem)],
            session.Transcript.Select(i => i.GetType()).ToArray());
        Assert.Equal("Собери проект", ((UserMessageItem)session.Transcript[0]).Text);
        Assert.Equal(("готово · 4 с", 0), (((ToolGroupItem)session.Transcript[2]).Steps[0].StatusText, ((ToolGroupItem)session.Transcript[2]).Steps[0].ExitCode)); // код выхода пришёл из toolUseResult
        Assert.Equal((SessionState.Exited, true, false, "Ручное имя"), (session.State, session.HasEnded, session.IsRunning, session.Title));
        Assert.Equal((false, true), (session.SendCommand.CanExecute, session.ResumeCommand.CanExecute)); // закрытая: писать нельзя, продолжить можно
    }
}
