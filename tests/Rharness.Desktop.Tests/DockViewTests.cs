using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Rharness.Desktop.Views;
using Rharness.Desktop.Views.Home;
using Rharness.Desktop.Views.Home.Dock;
using Rharness.Presentation.Shell;

namespace Rharness.Desktop.Tests;

/// <summary>Dock правой колонки (R0.6b, кадр H): панели «Изменения» и «Процесс» с общей шапкой, дифф, перезапуск, «±», «✕»,
/// перетаскивание за шапку настоящей мышью, сохранение раскладки.</summary>
public sealed class DockViewTests : HeadlessTest
{
    [Fact]
    public async Task Panels_render_content_collapse_hide_and_reorder_by_drag()
    {
        var store = new MemoryShellLayoutStore();
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            var dock = app.Shell!.Dock;
            supervisor.Event("s_1", 2, "processState", """{"state":"running","pid":48212}""");
            supervisor.Event("s_1", 3, "fileEdit", $$"""{"toolCallId":"tc_2","path":"src/App.cs","addLines":2,"delLines":1,"diff":"{{SessionScenario.AppCsDiff}}"}""");
            supervisor.Event("s_1", 4, "fileEdit", $$"""{"toolCallId":"tc_3","path":"notes.md","addLines":2,"delLines":0,"diff":"{{SessionScenario.NotesDiff}}"}""");
            await Ui.SettleAsync(app);
            window.UpdateLayout();

            var host = window.Find<DockView>()!;
            var panels = host.All<DockPanelView>().Where(panel => panel.IsEffectivelyVisible).ToList();
            Assert.Equal(["changes", "process", "processes", "context"], panels.Select(panel => ((DockPanelViewModel)panel.DataContext!).Key).ToArray());
            Assert.Equal(32, panels[0].Find<Grid>(grid => grid.Name == "DragHandle")!.MinHeight); // шапка 32 px
            Assert.Equal("за ход · 2 файла", dock.Panel("changes")!.Subtitle); // подзаголовок шапки — от содержимого
            var changes = window.Find<ChangesCardView>()!;
            Assert.NotNull(changes.VisibleText("2 файла +4 −1"));
            Assert.NotNull(changes.VisibleText("App.cs"));
            Assert.Equal(Color.Parse("#7be394"), ((ISolidColorBrush)changes.VisibleText("+4")!.Foreground!).Color);
            Assert.Null(changes.Find<DiffView>(view => view.IsEffectivelyVisible));
            window.Click(changes.Find<Button>(button => button.Classes.Contains("row"))!);
            window.UpdateLayout();
            Assert.Same(session.Panels.Changes.Files[0], session.Panels.Changes.SelectedFile);
            Assert.NotNull(changes.Find<DiffView>(view => view.IsEffectivelyVisible));
            var process = window.Find<ProcessCardView>()!;
            Assert.NotNull(process.VisibleText("Работает · PID 48212"));
            var restart = process.Find<Button>(button => button.Content as string == "Перезапустить")!;
            Assert.Same(session.RestartCommand, restart.Command);
            window.Snapshot("r06-dock");

            // «±»: свёрнута — шапка на месте, содержимое скрыто; в раскладке — collapsed
            window.Click(panels[0].Find<Button>(button => button.Command == dock.Panel("changes")!.ToggleCommand)!);
            Assert.True(dock.Panel("changes")!.IsCollapsed);
            Assert.True(store.Current!.Panels!.Single(panel => panel.Key == "changes").Collapsed);
            window.UpdateLayout();
            Assert.False(changes.IsEffectivelyVisible);
            Assert.True(panels[0].IsEffectivelyVisible);

            // «✕»: панель уходит из колонки, остаётся в меню
            window.Click(panels[1].Find<Button>(button => button.Command == dock.Panel("process")!.HideCommand)!);
            Assert.False(dock.Panel("process")!.IsVisible);
            window.UpdateLayout();
            Assert.False(process.IsEffectivelyVisible);
            Assert.False(store.Current!.Panels!.Single(panel => panel.Key == "process").Visible);

            // перетаскивание «Процесс» (вернули) над «Изменениями»: захват указателя, сдвиг > 6 px, отпускание — порядок и файл
            dock.Show("process");
            window.UpdateLayout();
            var header = panels[1].Find<Grid>(grid => grid.Name == "DragHandle")!;
            var target = panels[0].Find<Grid>(grid => grid.Name == "DragHandle")!;
            var from = header.TranslatePoint(new Point(header.Bounds.Width / 2, header.Bounds.Height / 2), window)!.Value;
            var to = target.TranslatePoint(new Point(target.Bounds.Width / 2, 2), window)!.Value;
            window.MouseMove(from, RawInputModifiers.None);
            window.MouseDown(from, MouseButton.Left, RawInputModifiers.None);
            window.MouseMove(from + new Vector(2, 2), RawInputModifiers.None); // меньше порога — ещё не тянут
            Assert.Null(host.DraggingPanel);
            window.MouseMove(new Point(from.X, from.Y - 20), RawInputModifiers.None);
            Assert.Same(dock.Panel("process"), host.DraggingPanel);
            Assert.True(dock.Panel("process")!.IsDragging);
            window.MouseMove(to, RawInputModifiers.None);
            Assert.True(dock.Panel("changes")!.IsDropBefore); // линия вставки над «Изменениями»
            Assert.True(panels[0].Find<Border>(border => border.Name == "DropTop")!.IsVisible);
            window.Snapshot("r06-dock-drag");
            window.MouseUp(to, MouseButton.Left, RawInputModifiers.None);
            Assert.Equal(["process", "changes", "processes", "context", "files", "git", "browser"], dock.Panels.Select(panel => panel.Key).ToArray()); // R0.7b/R0.9a: files/git/browser — в конце, выключены
            Assert.Equal(["process", "changes", "processes", "context", "files", "git", "browser"], store.Current!.Panels!.Select(panel => panel.Key).ToArray());
            Assert.Null(host.DraggingPanel);
            Assert.False(dock.Panel("changes")!.IsDropBefore);
            window.UpdateLayout();
            Assert.False(panels[0].Find<Border>(border => border.Name == "DropTop")!.IsVisible);
        }, layoutStore: store);
    }
}
