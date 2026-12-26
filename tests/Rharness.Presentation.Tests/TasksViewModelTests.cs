using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Стикер «Задачи» (R0.6b): список из <c>session/tasks</c> при получении id, обновление по <c>session/tasksChanged</c>,
/// завершённые — счётчиком, сворачивание в шапку.</summary>
public class TasksViewModelTests
{
    private const string StartS1 =
        """{"sessionId":"s_1","model":"claude-sonnet-4-5","cwd":"C:\\work\\app","permissionMode":"acceptEdits","capabilities":["thinking","usage","interrupt"]}""";

    private const string OAuthValid =
        """{"accounts":[{"id":"claude:oauth","harness":"claude","name":"Claude Code (OAuth)","kind":"native","source":"config","status":"valid"}]}""";

    /// <summary>Супервизор сценария сессии (как в SessionViewModelTests): установленный Claude, рабочий аккаунт, пустые ответы методов сессии.</summary>
    private static FakeSupervisor Supervisor(Action<FakeSupervisor>? extra = null) => new(s =>
    {
        s.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeInstalled);
        s.On(Methods.AccountsList, OAuthValid);
        s.On(Methods.SessionStart, StartS1);
        s.On(Methods.SessionSendMessage, "{}");
        s.On(Methods.SessionInterrupt, "{}");
        s.On(Methods.SessionClose, "{}");
        extra?.Invoke(s);
    });

    private const string ThreeTasks =
        """{"tasks":[{"id":"1","content":"Первая","status":"completed","updatedAt":"2026-12-26T09:35:00.829Z"},{"id":"2","content":"Вторая","status":"inProgress","updatedAt":"2026-12-26T09:35:01.491Z","activeForm":"Делаю вторую"},{"id":"3","content":"Третья","status":"pending","updatedAt":"2026-12-26T09:35:02.1Z"}],"updatedAt":"2026-12-26T09:35:02.1Z","source":"task"}""";

    [Fact]
    public async Task Стикер_ГрузитсяПриСтарте_ОбновляетсяПоУведомлению_ЗавершённыеСчётчиком()
    {
        var answers = 0;
        await using var supervisor = Supervisor(extra: s => s.On(Methods.SessionTasks, request => FakeSupervisor.Ok(request, answers++ == 0 ? """{"tasks":[]}""" : ThreeTasks)));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var draft = PresentationTest.Draft(app.Shell!);
        var tasks = draft.Tasks;
        Assert.False(tasks.HasTasks); // черновик — стикера нет
        Assert.Equal(0, supervisor.Count(Methods.SessionTasks));

        draft.Composer.Text = "Сделай три дела";
        await draft.SendCommand.ExecuteAsync();
        await PresentationTest.UntilAsync(() => supervisor.Count(Methods.SessionTasks) == 1); // id появился — список запросили
        Assert.False(tasks.HasTasks); // задач ещё не было

        supervisor.Notify(Methods.SessionTasksChanged, """{"sessionId":"s_1"}""");
        await PresentationTest.UntilAsync(() => tasks.HasTasks);
        Assert.Equal(2, supervisor.Count(Methods.SessionTasks)); // уведомление без payload — за списком пошли снова
        Assert.Equal((3, 1, "1/3"), (tasks.Total, tasks.Done, tasks.ProgressText));
        Assert.Equal(["2", "3"], tasks.Open.Select(task => task.Id).ToArray()); // выполненная — не в списке
        Assert.Equal(("Делаю вторую", true, false), (tasks.Open[0].DisplayText, tasks.Open[0].IsInProgress, tasks.Open[0].IsCompleted));
        Assert.Equal(("Третья", true, false), (tasks.Open[1].DisplayText, tasks.Open[1].IsPending, tasks.Open[1].IsInProgress));
        Assert.True(tasks.IsExpanded); // по умолчанию развёрнут
        await tasks.ToggleCommand.ExecuteAsync();
        Assert.False(tasks.IsExpanded); // одна строка шапки
    }

    [Fact]
    public async Task ЧужоеУведомлениеИгнорируется_СтарыйСупервизорМолчит()
    {
        await using var supervisor = Supervisor(extra: s => s.On(Methods.SessionTasks, request => FakeSupervisor.Fail(request, -32001, "not supported", """{"feature":"tasks"}""")));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var draft = PresentationTest.Draft(app.Shell!);
        draft.Composer.Text = "Привет";
        await draft.SendCommand.ExecuteAsync();
        await PresentationTest.UntilAsync(() => supervisor.Count(Methods.SessionTasks) == 1);
        await Task.Delay(50, PresentationTest.Ct);
        Assert.False(draft.Tasks.HasTasks); // ошибка — тихо, стикера нет

        supervisor.Notify(Methods.SessionTasksChanged, """{"sessionId":"s_other"}""");
        await Task.Delay(50, PresentationTest.Ct);
        Assert.Equal(1, supervisor.Count(Methods.SessionTasks)); // чужая сессия — без запроса
    }
}
