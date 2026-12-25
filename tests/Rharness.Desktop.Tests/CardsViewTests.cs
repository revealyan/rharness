using Avalonia.Controls;
using Avalonia.Media;
using Rharness.Desktop.Views.Home;

namespace Rharness.Desktop.Tests;

/// <summary>Колонка карточек (кадр H, feature 10.4): «Изменения» — файлы ± и дифф выбранного, «Процесс» — PID, stderr, перезапуск.</summary>
public sealed class CardsViewTests : HeadlessTest
{
    [Fact]
    public async Task Changes_card_lists_files_opens_diff_and_process_card_shows_pid_and_restart()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            supervisor.Event("s_1", 2, "processState", """{"state":"running","pid":48212}""");
            supervisor.Event("s_1", 3, "fileEdit", $$"""{"toolCallId":"tc_2","path":"src/App.cs","addLines":2,"delLines":1,"diff":"{{SessionScenario.AppCsDiff}}"}""");
            supervisor.Event("s_1", 4, "fileEdit", $$"""{"toolCallId":"tc_3","path":"notes.md","addLines":2,"delLines":0,"diff":"{{SessionScenario.NotesDiff}}"}""");
            await Ui.SettleAsync(app);
            window.UpdateLayout();

            var changes = window.Find<ChangesCardView>()!;
            Assert.NotNull(changes.VisibleText("Изменения"));
            Assert.NotNull(changes.VisibleText("за ход · 2 файла")); // подзаголовок шапки (кадр H), ± — рядом зелёным/красным
            Assert.NotNull(changes.VisibleText("+4"));
            Assert.NotNull(changes.VisibleText("−1"));
            Assert.NotNull(changes.VisibleText("App.cs"));
            Assert.NotNull(changes.VisibleText("notes.md"));
            Assert.Equal(Color.Parse("#7be394"), ((ISolidColorBrush)changes.VisibleText("+2")!.Foreground!).Color);
            Assert.Equal(Color.Parse("#ffa8a2"), ((ISolidColorBrush)changes.VisibleText("−1")!.Foreground!).Color);
            Assert.Null(changes.Find<TextBlock>(block => block.Text == "−0" && block.IsEffectivelyVisible)); // без удалённых строк — только «+2»
            Assert.Null(changes.Find<DiffView>(view => view.IsEffectivelyVisible)); // дифф закрыт до клика

            var row = changes.Find<Button>(button => button.Classes.Contains("row"))!;
            window.Click(row);
            window.UpdateLayout();
            Assert.Same(session.Cards.Changes.Files[0], session.Cards.Changes.SelectedFile);
            var diff = changes.Find<DiffView>(view => view.IsEffectivelyVisible);
            Assert.NotNull(diff);
            Assert.NotNull(diff!.VisibleText("+\tvar added = 3;"));
            window.Snapshot("home-changes");

            var process = window.Find<ProcessCardView>()!;
            Assert.NotNull(process.VisibleText("Работает · PID 48212"));
            Assert.NotNull(process.VisibleText("stderr пусто · супервизор child · stdio"));
            Assert.Null(process.VisibleText("события процесса ещё не было")); // после processState — строка состояния, не заглушка
            var restart = process.Find<Button>(button => button.Content as string == "Перезапустить")!;
            Assert.Same(session.RestartCommand, restart.Command);
            Assert.True(restart.IsEffectivelyEnabled);
            Assert.NotNull(window.Find<Button>(button => button.Flyout is Rharness.Desktop.Views.Home.CardsMenuFlyout && button.IsEffectivelyVisible)); // «+ Карточка» (иконка + текст) — заглушка меню карточек

            supervisor.Event("s_1", 5, "processState", """{"state":"exited","exitCode":1,"reason":"crash","stderrTail":"boom"}""");
            await Ui.SettleAsync(app);
            window.UpdateLayout();
            Assert.NotNull(process.VisibleText("Умер · код 1 — crash"));
            Assert.NotNull(process.VisibleText("boom"));
            Assert.Null(window.Find<Button>(button => button.Command == session.InterruptCommand && button.IsEffectivelyVisible));
        });
    }
}
