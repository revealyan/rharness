using Rharness.Client;
using Rharness.Presentation.Session;
using Rharness.Presentation.Shell;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>
/// R0.5: прошлые сессии (закрытые/умершие, из хранилища) в сайдбаре с именем и состоянием; открытие грузит
/// <c>session/history</c> страницами и строит транскрипт тем же кодом, что живые события; «Продолжить» → <c>session/start</c>
/// с <c>resumeSessionId</c>; «Переименовать» → <c>session/rename</c>.
/// </summary>
public partial class ShellViewModelTests
{
    private const string PastList =
        """{"sessions":[{"sessionId":"s_old","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet","state":"exited","waitingForApproval":false,"createdAt":"2026-12-25T13:00:00.000Z","lastEventAt":"2026-12-25T14:00:00.000Z","title":"План фриланса","endReason":"closed"},{"sessionId":"s_dead","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","state":"exited","waitingForApproval":false,"createdAt":"2026-12-25T12:00:00.000Z","lastEventAt":"2026-12-25T12:10:00.000Z","endReason":"processExited"}]}""";

    private const string StartNew =
        """{"sessionId":"s_new","model":"claude-sonnet-4-5","cwd":"C:\\work\\app","permissionMode":"default","capabilities":["thinking","usage","resume"]}""";

    private static string HistoryPage(string sessionId, string nextAfterSeq, params (long Seq, string Kind, string Payload)[] events) =>
        $$"""{"events":[{{string.Join(",", events.Select(e => PresentationTest.EventParams(sessionId, e.Seq, e.Kind, e.Payload)))}}],"nextAfterSeq":{{nextAfterSeq}}}""";

    private static readonly (long, string, string)[] Page1 = [(1, "processState", """{"state":"running","pid":4242}"""), (2, "textDelta", """{"text":"Сначала посмотрю референсы"}""")];

    private static readonly (long, string, string)[] Page2 =
        [(3, "turnEnd", """{"durationMs":32000,"stopReason":"endTurn"}"""), (4, "processState", """{"state":"exited","exitCode":0,"reason":"closed"}"""), (5, "sessionEnd", """{"reason":"closed"}""")];

    private static FakeSupervisor PastSupervisor(Action<FakeSupervisor>? extra = null, Func<RpcMessage, RpcMessage?>? history = null) => new(s =>
    {
        s.On(Methods.SessionList, PastList);
        s.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeInstalled);
        s.On(Methods.AccountsList, """{"accounts":[{"id":"claude:oauth","harness":"claude","name":"Claude Code (OAuth)","kind":"oauth","source":"config","status":"valid"}]}""");
        s.On(Methods.SessionStart, StartNew);
        s.On(Methods.SessionRename, "{}");
        s.On(Methods.SessionHistory, history ?? (request => FakeSupervisor.Ok(request, AfterSeq(request) == 0 ? Page(1) : Page(2))));
        extra?.Invoke(s);
    });

    private static string Page(int number) => number == 1 ? HistoryPage("s_old", "2", Page1) : HistoryPage("s_old", "null", Page2);

    private static long AfterSeq(RpcMessage request) =>
        PresentationTest.Params(request, ProtocolJson.Wire.SessionHistoryParams).AfterSeq ?? 0;

    private static async Task<SessionViewModel> OpenPastAsync(FakeSupervisor supervisor, ShellViewModel shell)
    {
        var session = shell.Open(Row(shell, "s_old"));
        await PresentationTest.UntilAsync(() => session.HistoryLoaded);
        return session;
    }

    [Fact]
    public async Task ПрошлыеСессии_ВСайдбареСИменемИСостоянием_ЖивыхНет()
    {
        await using var supervisor = PastSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;

        var old = Row(shell, "s_old");
        Assert.Equal(("План фриланса", "закрыта", "claude · sonnet", SessionState.Exited), (old.TitleText, old.StatusText, old.Subtitle, old.State));
        Assert.Equal(SessionEndReason.Closed, old.EndReason);
        Assert.Equal("умерла", Row(shell, "s_dead").StatusText);
        Assert.Equal((2, false, 0), (shell.TotalCount, shell.HasLiveSessions, shell.WaitingCount));
        Assert.Equal(Formatting.Time(new DateTime(2026, 12, 25, 14, 0, 0, DateTimeKind.Utc)), old.LastEventText);
    }

    [Fact]
    public async Task ОткрытьПрошлую_ИсторияСтраницами_ТранскриптПостроен_МожноПродолжить()
    {
        await using var supervisor = PastSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;

        var session = await OpenPastAsync(supervisor, shell);

        Assert.Equal(2, supervisor.Count(Methods.SessionHistory));
        Assert.Equal(0, AfterSeq(supervisor.Requests.Where(r => r.Method == Methods.SessionHistory).First()));
        Assert.Equal(2, AfterSeq(supervisor.Requests.Where(r => r.Method == Methods.SessionHistory).Last()));
        Assert.Equal([typeof(AssistantTextItem), typeof(TurnSummaryItem), typeof(ProcessExitedItem)], session.Transcript.Select(i => i.GetType()).ToArray());
        Assert.Equal("Сначала посмотрю референсы", ((AssistantTextItem)session.Transcript[0]).Text);
        Assert.Equal((SessionState.Exited, true, "План фриланса"), (session.State, session.HasEnded, session.Title));
        Assert.Equal((true, false), (session.ResumeCommand.CanExecute, session.SendCommand.CanExecute)); // закрытая: писать нельзя, продолжить можно
        Assert.Same(session, shell.ActiveSession);
        Assert.Same(session, shell.Open(Row(shell, "s_old"))); // одна сессия на id, историю не грузим повторно
        Assert.Equal(2, supervisor.Count(Methods.SessionHistory));
    }

    [Fact]
    public async Task Продолжить_SessionStartСResumeSessionId_ТранскриптПродолжается()
    {
        await using var supervisor = PastSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var session = await OpenPastAsync(supervisor, shell);

        await session.ResumeCommand.ExecuteAsync();
        Assert.Equal((true, false, false), (session.IsResuming, session.ResumeCommand.CanExecute, session.SendCommand.CanExecute)); // режим возобновления; текст пуст — отправка закрыта
        session.Composer.Text = "Что я спрашивал?";
        Assert.True(session.SendCommand.CanExecute);
        await session.SendCommand.ExecuteAsync();

        var spec = supervisor.Request(Methods.SessionStart).Params!.Value.GetRawText();
        Assert.Contains("\"resumeSessionId\":\"s_old\"", spec);
        Assert.Contains("\"prompt\":\"Что я спрашивал?", spec);
        Assert.Contains("\"projectPath\":\"C:\\\\work\\\\app\"", spec);
        Assert.Equal(("s_new", false, SessionState.Running), (session.SessionId, session.IsResuming, session.State));
        Assert.Equal(3, shell.TotalCount); // старая строка осталась, новая появилась
        Assert.Equal("План фриланса", Row(shell, "s_new").Title);
        Assert.IsType<UserMessageItem>(session.Transcript[3]); // история + сообщение человека в одном окне
    }

    [Fact]
    public async Task Переименовать_SessionRename_ИмяВСтрокеИСессии()
    {
        await using var supervisor = PastSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var session = await OpenPastAsync(supervisor, shell);

        Assert.True(session.BeginRenameCommand.CanExecute);
        await session.BeginRenameCommand.ExecuteAsync();
        Assert.Equal((true, "План фриланса", true), (session.IsRenaming, session.TitleEditText, session.RenameCommand.CanExecute)); // текущее имя в поле — можно сохранить
        session.TitleEditText = "  Кошелёк  ";
        Assert.True(session.RenameCommand.CanExecute);
        await session.RenameCommand.ExecuteAsync();

        var parms = PresentationTest.Params(supervisor.Request(Methods.SessionRename), ProtocolJson.Wire.SessionRenameParams);
        Assert.Equal(("s_old", "Кошелёк"), (parms.SessionId, parms.Title));
        Assert.Equal(("Кошелёк", false, "Кошелёк"), (session.Title, session.IsRenaming, Row(shell, "s_old").Title));
        Assert.True(session.BeginRenameCommand.CanExecute); // правку можно открыть снова
    }

    [Fact]
    public async Task ЖивоеСобытиеВоВремяЗагрузкиИстории_КопитсяПрименяетсяПослеПовторыПропускаются()
    {
        RpcMessage? held = null;
        await using var supervisor = PastSupervisor(history: request =>
        {
            held = request;
            return null; // история «едет»: ответ пошлём сами
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var session = shell.Open(Row(shell, "s_old"));

        supervisor.Event("s_old", 2, "textDelta", """{"text":"дубль истории"}"""); // уже есть в истории
        supervisor.Event("s_old", 6, "textDelta", """{"text":"после истории"}"""); // живое, новее
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.Empty(session.Transcript); // копятся, пока история грузится

        supervisor.Reply(held!, RpcMessage.Success(held!.Id!.Value, PresentationTest.Element(HistoryPage("s_old", "null", Page1))));
        await PresentationTest.UntilAsync(() => session.HistoryLoaded);

        Assert.Equal("Сначала посмотрю референсыпосле истории", ((AssistantTextItem)session.Transcript[0]).Text); // дубль seq 2 пропущен
    }
}
