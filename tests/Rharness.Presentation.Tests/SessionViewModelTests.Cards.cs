using System.ComponentModel;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Баг-лист 2 и 4: карточка «Процесс» пересчитывает строку состояния; карточка «Изменения» открывается командой.</summary>
public partial class SessionViewModelTests
{
    [Fact]
    public async Task КарточкаПроцесса_СтрокаСостоянияПересчитываетсяПриКаждомФакте()
    {
        await using var supervisor = Supervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var session = PresentationTest.Draft(app.Shell!);
        session.Composer.Text = "Привет";
        await session.SendCommand.ExecuteAsync();
        var process = session.Panels.Process;
        var raised = 0;
        process.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ProcessCardViewModel.StatusText))
            {
                raised++;
            }
        };

        supervisor.Event("s_1", 2, "processState", """{"state":"running","pid":48212}""");
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.Equal(("Работает · PID 48212", true), (process.StatusText, process.IsRunning));

        supervisor.Event("s_1", 3, "processState", """{"state":"exited","exitCode":1,"reason":"crash","stderrTail":"boom"}""");
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.Equal("Умер · код 1 — crash", process.StatusText);
        Assert.True(raised >= 2, "второе событие тоже должно поднять StatusText"); // не «застряло на первом»
        Assert.True(process.HasExited);
    }

    [Fact]
    public void КарточкаИзменений_КомандаОткрытияВыбираетФайл()
    {
        var card = new ChangesCardViewModel();
        var first = new FileChangeViewModel("tc_1", @"src\A.cs", 2, 1, "--- a\n+++ b\n", DateTime.UtcNow);
        var second = new FileChangeViewModel("tc_2", @"src\B.cs", 1, 0, "--- a\n+++ b\n", DateTime.UtcNow);
        card.Add(first);
        card.Add(second);

        Assert.True(card.OpenCommand.CanExecute(first));
        card.OpenCommand.Execute(first);
        Assert.Same(first, card.SelectedFile);
        card.OpenCommand.Execute(second);
        Assert.Same(second, card.SelectedFile);
        card.OpenCommand.Execute(first); // повторное открытие — просто выбор
        Assert.Same(first, card.SelectedFile);
        System.Windows.Input.ICommand command = card.OpenCommand;
        Assert.False(command.CanExecute(null)); // пустой параметр (биндинк не дал) — недоступна и ничего не меняет
        command.Execute(null);
        Assert.Same(first, card.SelectedFile);
    }
}
