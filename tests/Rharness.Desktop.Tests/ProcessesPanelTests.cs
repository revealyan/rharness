using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Rharness.Desktop.Views.Home;
using Rharness.Desktop.Views.Home.Dock;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Панель «Процессы и порты» в dock (R0.6b): открытие панели — process/list + ports/list + process/watch, снимок — дерево
/// с отступами и колонками, порты ссылкой; скрытие панели — process/unwatch.</summary>
public sealed class ProcessesPanelTests : HeadlessTest
{
    private const string List =
        """{"processes":[{"pid":44128,"parentPid":51580,"name":"claude.exe","sessionId":"s_1","startTime":"2026-12-26T09:34:53.218Z","workingSetMb":368.9,"cpuMs":93},{"pid":41976,"parentPid":44128,"name":"bash.exe","sessionId":"s_1","workingSetMb":7},{"pid":35572,"parentPid":41976,"name":"bash.exe","sessionId":"s_1","workingSetMb":12.5,"cpuMs":0},{"pid":32956,"parentPid":35572,"name":"powershell.exe","sessionId":"s_1","workingSetMb":72.5}]}""";

    private const string Ports =
        """{"ports":[{"protocol":"tcp","address":"0.0.0.0","port":18765,"pid":32956,"sessionId":"s_1","name":"powershell.exe"},{"protocol":"udp","address":"::","port":5353,"pid":41976,"sessionId":"s_1","name":"bash.exe"}]}""";

    [Fact]
    public async Task Processes_panel_watches_builds_tree_lists_ports_and_unwatches_when_hidden()
    {
        var supervisor = SessionScenario.Supervisor(fake =>
        {
            fake.On(Methods.ProcessList, List);
            fake.On(Methods.PortsList, Ports);
        });
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            var processes = session.Panels.Processes;
            await Ui.UntilAsync(() => supervisor.Count(Methods.ProcessWatch) >= 1); // панель показана в колонке — подписка
            Assert.Equal(1, supervisor.Count(Methods.ProcessList));
            Assert.Equal(1, supervisor.Count(Methods.PortsList));
            await Ui.UntilAsync(() => processes.Rows.Count == 4);
            window.UpdateLayout();
            var view = window.Find<ProcessesPanelView>()!;
            Assert.True(view.IsEffectivelyVisible);
            Assert.Equal("4 процесса · 2 порта", processes.StatusText);
            Assert.NotNull(view.VisibleText("4 процесса · 2 порта"));
            Assert.NotNull(view.VisibleText("claude.exe"));
            Assert.NotNull(view.VisibleText("0,9 %"));
            Assert.NotNull(view.VisibleText("368,9 МБ"));
            Assert.Equal(new Thickness(0), Row(view, "claude.exe").Margin); // корень — без отступа
            Assert.Equal(new Thickness(48, 0, 0, 0), Row(view, "powershell.exe").Margin); // глубина 3 — 16 × 3
            var link = view.Find<Button>(button => button.Tag as string == "http://localhost:18765/")!;
            Assert.True(link.IsEffectivelyVisible);
            Assert.NotNull(view.VisibleText(":::5353")); // UDP — без ссылки: только адрес
            Assert.False(view.Find<Button>(button => button.Tag as string == "http://localhost:5353/")!.IsEffectivelyVisible); // кнопка UDP скрыта
            window.Snapshot("r06-processes");

            // снимок по подписке — дерево и порты обновляются
            supervisor.Notify(Methods.ProcessSnapshot, """{"sessionId":"s_1","at":"2026-12-26T09:35:10Z","processes":[{"pid":44128,"parentPid":51580,"name":"claude.exe","sessionId":"s_1","cpuMs":1250,"workingSetMb":400}],"ports":[]}""");
            await Ui.UntilAsync(() => processes.Rows.Count == 1);
            window.UpdateLayout();
            Assert.NotNull(view.VisibleText("12,5 %"));
            Assert.NotNull(view.VisibleText("1 процесс · 0 портов"));
            Assert.Null(view.Find<Button>(button => button.Tag as string == "http://localhost:18765/" && button.IsEffectivelyVisible)); // порты ушли — ссылки нет

            // «✕» панели — подписка гаснет
            var panel = window.Find<DockPanelView>(candidate => candidate.DataContext is Rharness.Presentation.Shell.DockPanelViewModel { Key: "processes" })!;
            window.Click(panel.Find<Button>(button => button.Command == app.Shell!.Dock.Panel("processes")!.HideCommand)!);
            await Ui.UntilAsync(() => supervisor.Count(Methods.ProcessUnwatch) >= 1);
            Assert.False(view.IsEffectivelyVisible);
        });
    }

    /// <summary>Строка дерева по имени процесса: Grid шаблона строки (отступ — его Margin).</summary>
    private static Grid Row(Visual view, string name) => view.Find<TextBlock>(block => block.Text == name)!.GetVisualParent() as Grid ?? throw new InvalidOperationException(name);
}
