using System.ComponentModel;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Баг-лист 3, 6, 7: спека из чипов пересчитывает команды; имя сессии из списка; аргументы шага отдельно.</summary>
public partial class SessionViewModelTests
{
    [Fact]
    public async Task СменаЧипаСпеки_ПересчитываетSendCommand_БезИзмененияТекста()
    {
        await using var supervisor = Supervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var draft = app.Shell!.NewSession(); // проект пуст — списков сессий нет
        Assert.Equal(string.Empty, draft.Composer.Project.Value);
        draft.Composer.Text = "Привет";
        var changes = 0;
        draft.SendCommand.CanExecuteChanged += (_, _) => changes++;

        Assert.False(draft.SendCommand.CanExecute); // есть текст, нет проекта
        draft.Composer.Project.Value = @"C:\work\app"; // вписали путь в чип — текст не трогали
        Assert.True(draft.SendCommand.CanExecute);
        Assert.Equal(1, changes);

        draft.Composer.Harness.Selected = null; // сбросили харнес — аккаунт этого харнеса сбросился тоже (R0.11b): два пересчёта
        Assert.False(draft.SendCommand.CanExecute);
        Assert.Null(draft.Composer.Account.SelectedValue);
        Assert.Equal(3, changes);
        draft.Composer.Harness.SetOptions([new("claude", "Claude Code")], "claude"); // харнес вернулся — аккаунт и модель подставились
        Assert.True(draft.SendCommand.CanExecute);
        Assert.Equal("claude:oauth", draft.Composer.Account.SelectedValue);
        Assert.Equal(5, changes);
    }

    [Fact]
    public async Task СессияИзСписка_ИмяПоВремениПокаНетСообщения_ПотомИзПервогоСообщения()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.SessionList, """{"sessions":[{"sessionId":"s_7","harness":"claude","accountId":"a","projectPath":"C:\\work\\app","model":"m","state":"idle","waitingForApproval":false,"createdAt":"2026-12-25T09:05:00Z","lastEventAt":null}]}""");
            s.On(Methods.SessionSendMessage, "{}");
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var session = shell.Open(shell.Projects.SelectMany(group => group.Sessions).Single());
        Assert.Equal("Сессия · " + Formatting.Time(new DateTime(2026, 12, 25, 9, 5, 0, DateTimeKind.Utc).ToLocalTime()), session.Title);

        session.Composer.Text = "Первый вопрос\nвторая строка";
        await session.SendCommand.ExecuteAsync();
        Assert.Equal("Первый вопрос", session.Title); // имя — первая строка первого сообщения
        Assert.Equal("Первый вопрос", shell.SelectedSession!.Title); // и в строке сайдбара
        Assert.Equal("Первый вопрос", shell.SelectedSession.TitleText);

        session.Composer.Text = "Второй";
        await session.SendCommand.ExecuteAsync();
        Assert.Equal("Первый вопрос", session.Title); // дальше имя не меняется
    }

    [Fact]
    public async Task ШагИнструмента_АргументыОтдельноОтИмени()
    {
        await using var supervisor = Supervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var session = await StartedAsync(supervisor, app);
        supervisor.Event("s_1", 3, "toolStart", """{"toolCallId":"tc_1","name":"Read","input":{"file_path":"C:\\work\\app\\Program.cs"}}""");
        supervisor.Event("s_1", 4, "toolStart", """{"toolCallId":"tc_2","name":"Edit","input":{"file_path":"src/App.cs"}}""");
        supervisor.Event("s_1", 5, "fileEdit", """{"toolCallId":"tc_2","path":"src/App.cs","addLines":2,"delLines":1,"diff":"--- a\n+++ b\n"}""");
        supervisor.Event("s_1", 6, "toolStart", """{"toolCallId":"tc_3","name":"Grep","input":{"pattern":"TODO","output_mode":"content"}}""");
        await PresentationTest.BarrierAsync(app.Client!);

        var steps = Assert.Single(session.Transcript.OfType<ToolGroupItem>()).Steps;
        Assert.Equal([@"C:\work\app\Program.cs", "src/App.cs", "TODO"], steps.Select(step => step.ArgumentsText).ToArray());
        Assert.Equal(["Read C:\\work\\app\\Program.cs", "Edit: src/App.cs", "Grep TODO"], steps.Select(step => step.Summary).ToArray());
        Assert.Equal("Grep", steps[2].Name);
    }

    [Fact]
    public void ArgumentsText_УведомляетсяВместеСSummary()
    {
        var step = new ToolStepItem("tc", "Bash", PresentationTest.Element("""{"command":"dotnet test"}"""), DateTime.UtcNow);
        var raised = new List<string?>();
        step.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        step.AttachCommand("dotnet test");
        Assert.Equal("dotnet test", step.ArgumentsText);
        Assert.Contains(nameof(ToolStepItem.ArgumentsText), raised);
        Assert.Contains(nameof(ToolStepItem.Summary), raised);
    }
}
