using Rharness.Presentation.Shell;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>
/// Главная: сайдбар «проект › сессии» (features 4.1, 4.4, 4.8, 4.10) — группы по папке проекта, последние сверху,
/// счётчики все/ждут, live-статусы из событий, закрытая уходит; новая сессия — черновик; открытие строки — одна сессия на id.
/// </summary>
public partial class ShellViewModelTests
{
    private const string List =
        """{"sessions":[{"sessionId":"s_1","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet","state":"idle","waitingForApproval":false,"createdAt":"2026-12-21T13:00:00.000Z","lastEventAt":"2026-12-21T14:00:00.000Z"},{"sessionId":"s_2","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","state":"waiting","waitingForApproval":true,"createdAt":"2026-12-21T13:30:00.000Z","lastEventAt":"2026-12-21T14:05:00.000Z"},{"sessionId":"s_3","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\site","state":"running","waitingForApproval":false,"createdAt":"2026-12-21T12:00:00.000Z","lastEventAt":"2026-12-21T14:10:00.000Z"}]}""";

    private static SessionListItemViewModel Row(ShellViewModel shell, string id) =>
        shell.Projects.SelectMany(group => group.Sessions).Single(session => session.SessionId == id);

    [Fact]
    public async Task Сайдбар_ГруппыПоПроекту_ПоследниеСверху_СчётчикиВсеЖдут()
    {
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.SessionList, List));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        Assert.Null(shell.Error);

        Assert.Equal(["site", "app"], shell.Projects.Select(group => group.Name).ToArray()); // у site последнее событие новее
        var appGroup = shell.Projects[1];
        Assert.Equal(@"C:\work\app", appGroup.ProjectPath);
        Assert.Equal(["s_2", "s_1"], appGroup.Sessions.Select(session => session.SessionId).ToArray());
        Assert.Equal(("ждёт", true, "claude"), (appGroup.Sessions[0].StatusText, appGroup.Sessions[0].NeedsAttention, appGroup.Sessions[0].TitleText.Split(" · ")[0]));
        Assert.Equal("claude · sonnet", appGroup.Sessions[1].Subtitle);
        Assert.True(appGroup.NeedsAttention);
        Assert.True(appGroup.IsExpanded);
        Assert.Equal(("Все: 3 · Ждут: 1", 3, 1), (shell.CountersText, shell.TotalCount, shell.WaitingCount));
    }

    [Fact]
    public async Task События_ОбновляютСтатусыСтрок_ЗакрытаяУходит_ЗапросАпруваСтавитЖдёт()
    {
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.SessionList, List));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;

        supervisor.Event("s_1", 2, "textDelta", """{"text":"…"}""");
        supervisor.Event("s_1", 3, "approval", """{"approvalId":"a_1","tool":"Bash","input":{},"description":"Запустить","status":"pending"}""");
        supervisor.Event("s_2", 9, "turnEnd", """{"durationMs":1,"stopReason":"endTurn"}""");
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.Equal(SessionState.Waiting, Row(shell, "s_1").State); // текст → работает, апрув → ждёт
        Assert.Equal(SessionState.Idle, Row(shell, "s_2").State);
        Assert.Equal(SessionState.Running, Row(shell, "s_3").State);
        Assert.Equal(1, shell.WaitingCount);
        Assert.Equal(("site", "app"), (shell.Projects[0].Name, shell.Projects[1].Name));

        supervisor.Event("s_3", 2, "processState", """{"state":"exited","exitCode":137,"reason":"kill"}""");
        supervisor.Event("s_3", 3, "sessionEnd", """{"reason":"processExited"}""");
        supervisor.Event("s_1", 4, "sessionEnd", """{"reason":"closed"}""");
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.Equal(("упала", 2), (Row(shell, "s_3").StatusText, shell.TotalCount));
        Assert.DoesNotContain(shell.Projects.SelectMany(group => group.Sessions), session => session.SessionId == "s_1");
        Assert.Equal(0, shell.WaitingCount);

        // запрос прав (раздел 5) — раньше события approval pending
        supervisor.Transport.Send("""{"jsonrpc":"2.0","id":101,"method":"approval/request","params":{"approvalId":"a_9","sessionId":"s_2","tool":"Edit","input":{"file_path":"x"},"description":"Изменить файл: x","timeoutMs":300000}}""");
        await PresentationTest.BarrierBothWaysAsync(app.Client!); // и ответ цикла чтения на запрос супервизор уже записал
        Assert.Equal(SessionState.Waiting, Row(shell, "s_2").State); // запрос прав до события approval
        Assert.Equal(1, shell.WaitingCount);
        Assert.Contains(supervisor.Requests, message => message.Id == 101L && message.Method is null && message.Error is null); // подтверждение «карточка показана»
    }

    [Fact]
    public async Task НоваяСессия_Черновик_ОткрытиеСтрокиДаётОднуСессиюНаИд()
    {
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.SessionList, List));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;

        await shell.NewSessionCommand.ExecuteAsync();
        var draft = shell.ActiveSession;
        Assert.NotNull(draft);
        Assert.True(draft!.IsDraft);
        Assert.Null(draft.SessionId);
        Assert.Same(draft, Assert.Single(shell.Sessions));
        Assert.Equal(@"C:\work\site", draft.Composer.Project.Value); // последний проект
        Assert.Equal(3, shell.TotalCount); // черновик в сайдбар не попадает

        await shell.CloseActiveCommand.ExecuteAsync();
        Assert.Null(shell.ActiveSession);
        Assert.Empty(shell.Sessions);

        var opened = shell.Open(Row(shell, "s_1"));
        Assert.Equal(("s_1", false, "sonnet"), (opened.SessionId, opened.IsDraft, opened.Model));
        Assert.Same(opened, shell.ActiveSession);
        Assert.Same(opened, shell.Open(Row(shell, "s_1")));
        Assert.Single(shell.Sessions);
        Assert.False(opened.SendCommand.CanExecute);
        opened.Composer.Text = "Ещё";
        Assert.True(opened.SendCommand.CanExecute);
    }

    [Fact]
    public async Task ЗакрытьИзСайдбара_УходитSessionClose()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.SessionList, List);
            s.On(Methods.SessionClose, "{}");
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);

        await app.Shell!.CloseAsync(Row(app.Shell!, "s_2"));

        Assert.Equal("s_2", PresentationTest.Params(supervisor.Request(Methods.SessionClose), ProtocolJson.Wire.SessionCloseParams).SessionId);
    }
}
