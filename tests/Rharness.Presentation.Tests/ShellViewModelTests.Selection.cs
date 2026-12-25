using Rharness.Presentation.Shell;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Баг-лист 4: выбор строки сайдбара — двусторонний (OpenCommand / SelectedSession), подсветка следует за активной сессией.</summary>
public partial class ShellViewModelTests
{
    [Fact]
    public async Task ВыборСтроки_OpenCommandИSelectedSessionОткрываютСессию_ПодсветкаСледуетЗаАктивной()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.SessionList, List);
            s.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeInstalled);
            s.On(Methods.AccountsList, """{"accounts":[{"id":"claude:oauth","harness":"claude","name":"Claude Code (OAuth)","kind":"native","source":"config","status":"valid"}]}""");
            s.On(Methods.SessionStart, """{"sessionId":"s_9","model":"m","cwd":"C:\\work\\app","permissionMode":"default","capabilities":[]}""");
            s.On(Methods.SessionClose, "{}");
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        Assert.Null(shell.SelectedSession); // ничего не открыто

        // команда биндинга строки: параметр — строка
        var row1 = Row(shell, "s_1");
        Assert.True(shell.OpenCommand.CanExecute(row1));
        shell.OpenCommand.Execute(row1);
        Assert.Same(row1, shell.SelectedSession); // открыли программно — строка подсвечена
        Assert.Equal("s_1", shell.ActiveSession!.SessionId);

        // свойство выбора (SelectedItem из UI) — открывает ту же сессию, затем другую; null выбор не меняет
        shell.SelectedSession = Row(shell, "s_1");
        Assert.Same(shell.Sessions[0], shell.ActiveSession); // одна сессия на id
        shell.SelectedSession = Row(shell, "s_2");
        Assert.Same(Row(shell, "s_2"), shell.SelectedSession);
        Assert.Equal("s_2", shell.ActiveSession!.SessionId);
        shell.SelectedSession = null;
        Assert.Same(Row(shell, "s_2"), shell.SelectedSession);

        // новый черновик — строки нет; после старта строка появилась и сразу подсвечена
        var draft = shell.NewSession();
        Assert.Null(shell.SelectedSession);
        draft.Composer.Text = "Привет";
        await draft.SendCommand.ExecuteAsync();
        Assert.Equal(("s_9", "Привет"), (shell.SelectedSession!.SessionId, shell.SelectedSession.Title));

        // закрыли — вид ушёл, активной и выбранной нет; строка остаётся «закрыта» (R0.5: историю можно продолжить)
        await shell.CloseActiveCommand.ExecuteAsync();
        supervisor.Event("s_9", 2, "sessionEnd", """{"reason":"closed"}""");
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.Null(shell.ActiveSession);
        Assert.Null(shell.SelectedSession);
        Assert.Equal(4, shell.TotalCount);
        Assert.Equal(("закрыта", "Привет"), (Row(shell, "s_9").StatusText, Row(shell, "s_9").Title));
    }
}
