using Avalonia;
using Avalonia.Controls;
using Rharness.Desktop.Controls;
using Rharness.Desktop.Views;
using Rharness.Desktop.Views.Home;
using Rharness.Desktop.Views.Home.Dock;
using Rharness.Presentation.Shell;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>
/// R0.12b — полировка dock и транскрипта (кадр H, v2): шапка панели 32 (иконка 16, «±»/«✕» 24 на одной линии), строки 28 и
/// иконка строки на линии иконки шапки, первая панель на 40 от края, номера строк диффа выровнены по правому краю, ширина
/// колонки dock в узком окне (392 · 320 &lt; 1200 · 280 &lt; 1000), точки строк стикера задач — под иконкой шапки.
/// </summary>
public sealed class UiPolishDockViewTests : HeadlessTest
{
    [Fact]
    public async Task Dock_column_shrinks_in_narrow_window()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            await SessionScenario.StartedAsync(app, window);
            window.UpdateLayout();
            var columns = window.Find<Grid>(grid => grid.Name == "Columns")!;
            var dock = window.Find<DockView>()!;
            Assert.Equal(392, dock.Bounds.Width);
            Assert.Equal(1440 - 392, dock.TranslatePoint(default, window)!.Value.X);

            window.Width = 1100; // < 1200 → 320
            await Ui.Flush();
            window.UpdateLayout();
            Assert.Equal(320, columns.ColumnDefinitions[2].Width.Value);
            Assert.Equal(1100 - 320, dock.TranslatePoint(default, window)!.Value.X, 1);

            window.Width = 960; // MinWidth окна, < 1000 → 280: чат 428 вместо 316
            await Ui.Flush();
            window.UpdateLayout();
            Assert.Equal(280, columns.ColumnDefinitions[2].Width.Value);
            Assert.Equal(960 - 280, dock.TranslatePoint(default, window)!.Value.X, 1);
            var chat = window.Find<ChatView>()!;
            Assert.True(chat.Bounds.Width >= 420, $"чат {chat.Bounds.Width} px");
            window.Snapshot("r12b-dock-narrow");

            window.Width = 1440;
            await Ui.Flush();
            window.UpdateLayout();
            Assert.Equal(392, columns.ColumnDefinitions[2].Width.Value);
        });
    }

    [Fact]
    public async Task Panel_header_rows_and_diff_follow_frame_H()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            await SessionScenario.StartedAsync(app, window);
            supervisor.Event("s_1", 2, "processState", """{"state":"running","pid":48212}""");
            supervisor.Event("s_1", 3, "fileEdit", $$"""{"toolCallId":"tc_2","path":"src/App.cs","addLines":2,"delLines":1,"diff":"{{SessionScenario.AppCsDiff}}"}""");
            supervisor.Event("s_1", 4, "fileEdit", $$"""{"toolCallId":"tc_3","path":"notes.md","addLines":12,"delLines":0,"diff":"{{SessionScenario.NotesDiff}}"}""");
            await Ui.SettleAsync(app);
            window.UpdateLayout();

            var host = window.Find<DockView>()!;
            var panels = host.All<DockPanelView>().Where(panel => panel.IsEffectivelyVisible).ToList();
            var changes = panels[0];
            var handle = changes.Find<Grid>(grid => grid.Name == "DragHandle")!;
            Assert.True(changes.TranslatePoint(default, window)!.Value.Y >= 40, "первая панель — на 40 от края окна, как шапка чата");
            Assert.Equal(32, handle.Bounds.Height);

            // шапка: иконка 16 · название 15 Medium · подзаголовок 13 dim · «±» и «✕» 24 на одной линии
            var icon = handle.Find<StekloIcon>()!;
            Assert.Equal(16, icon.Size);
            var title = handle.Find<TextBlock>(block => block.Text == "Изменения")!;
            Assert.Equal(15, title.FontSize);
            Assert.Equal(Avalonia.Media.FontWeight.Medium, title.FontWeight);
            var subtitle = handle.Find<TextBlock>(block => block.Text == "за ход · 2 файла")!;
            Assert.Equal(13, subtitle.FontSize);
            Assert.Equal(8, subtitle.TranslatePoint(default, handle)!.Value.X - (title.TranslatePoint(default, handle)!.Value.X + title.Bounds.Width), 1);
            var buttons = handle.All<Button>().ToList();
            Assert.Equal(2, buttons.Count);
            Assert.All(buttons, button => Assert.Equal(24, button.Bounds.Height));
            Assert.All(buttons, button => Assert.Equal(24, button.Bounds.Width));
            Assert.Equal(buttons[0].TranslatePoint(new Point(12, 12), window)!.Value.Y, buttons[1].TranslatePoint(new Point(12, 12), window)!.Value.Y, 0.5);

            // строка файла: 28 px, иконка строки на линии иконки шапки (кадр H), имя — моно
            var row = changes.Find<ChangesCardView>()!.Find<Button>(button => button.Classes.Contains("row"))!;
            Assert.Equal(30, row.Bounds.Height); // Height 30 = базовый Button MinHeight 30 (v2 34, кадр H 27–31)
            var rowIcon = row.Find<StekloIcon>()!;
            Assert.Equal(icon.TranslatePoint(default, window)!.Value.X, rowIcon.TranslatePoint(default, window)!.Value.X, 0.5);
            Assert.Equal(16, rowIcon.Size);
            Assert.Contains("mono", row.Find<TextBlock>(block => block.Text == "App.cs")!.Classes);

            // дифф: номера строк по правому краю одной колонки (1- и 2-значные), шрифт 12/19
            window.Click(row);
            window.UpdateLayout();
            var diff = changes.Find<DiffView>(view => view.IsEffectivelyVisible)!;
            var numbers = diff.All<TextBlock>(block => block.Classes.Contains("faint") && int.TryParse(block.Text, out var parsed)).ToList();
            Assert.True(numbers.Count >= 2);
            Assert.All(numbers, number => Assert.Equal(12, number.FontSize));
            var rights = numbers.Select(number => number.TranslatePoint(new Point(number.Bounds.Width, 0), diff)!.Value.X).Distinct().ToList();
            Assert.True(rights.Max() - rights.Min() < 0.5, $"правые края номеров различаются: {string.Join(", ", rights.Select(right => right.ToString("F2")))}");
            window.Snapshot("r12b-changes");
        });
    }

    [Fact]
    public async Task Task_rows_dots_align_under_header_icon()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            supervisor.On(Methods.SessionTasks,
                """{"tasks":[{"id":"1","content":"Первая","status":"completed","updatedAt":"2026-12-26T09:35:00.829Z"},{"id":"2","content":"Вторая","status":"inProgress","updatedAt":"2026-12-26T09:35:01.491Z","activeForm":"Делаю вторую"},{"id":"3","content":"Третья","status":"pending","updatedAt":"2026-12-26T09:35:02.1Z"}],"updatedAt":"2026-12-26T09:35:02.1Z","source":"task"}""");
            supervisor.Notify(Methods.SessionTasksChanged, """{"sessionId":"s_1"}""");
            await Ui.UntilAsync(() => session.Tasks.HasTasks);
            window.UpdateLayout();
            var sticker = window.Find<TasksStickerView>()!;
            var header = sticker.Find<Button>(button => button.Classes.Contains("header"))!;
            var icon = header.Find<StekloIcon>()!;
            Assert.Equal(32, header.Bounds.Height);
            Assert.Equal(16, icon.Size);
            var iconCenter = icon.TranslatePoint(new Point(icon.Bounds.Width / 2, 0), window)!.Value.X;
            var dots = sticker.All<StatusDot>().ToList();
            Assert.Equal(2, dots.Count);
            Assert.All(dots, dot => Assert.Equal(iconCenter, dot.TranslatePoint(new Point(dot.Bounds.Width / 2, 0), window)!.Value.X, 0.5));
            var rows = sticker.Find<ItemsControl>(control => control.DataContext == session.Tasks)!.All<Grid>().ToList();
            Assert.All(rows, grid_ => Assert.Equal(28, grid_.Bounds.Height));
            window.Snapshot("r12b-tasks");
        });
    }
}
