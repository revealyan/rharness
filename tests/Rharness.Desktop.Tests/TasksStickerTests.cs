using Avalonia;
using Avalonia.Controls;
using Rharness.Desktop.Views.Home;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Стикер «Задачи» над композером (R0.6b, features 3.4): три состояния — задач нет (скрыт), развёрнут (◌ идущие, ○ ждущие,
/// «1/3 · ✓ 1»), свёрнут в шапку.</summary>
public sealed class TasksStickerTests : HeadlessTest
{
    private const string ThreeTasks =
        """{"tasks":[{"id":"1","content":"Первая","status":"completed","updatedAt":"2026-12-26T09:35:00.829Z"},{"id":"2","content":"Вторая","status":"inProgress","updatedAt":"2026-12-26T09:35:01.491Z","activeForm":"Делаю вторую"},{"id":"3","content":"Третья","status":"pending","updatedAt":"2026-12-26T09:35:02.1Z"}],"updatedAt":"2026-12-26T09:35:02.1Z","source":"task"}""";

    [Fact]
    public async Task Sticker_is_hidden_without_tasks_expands_and_collapses_to_header()
    {
        var supervisor = SessionScenario.Supervisor(fake => fake.On(Methods.SessionTasks, """{"tasks":[]}"""));
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            window.UpdateLayout();
            Assert.False(window.Find<TasksStickerView>()?.IsEffectivelyVisible ?? false); // задач нет — стикера нет

            supervisor.On(Methods.SessionTasks, ThreeTasks);
            supervisor.Notify(Methods.SessionTasksChanged, """{"sessionId":"s_1"}""");
            await Ui.UntilAsync(() => session.Tasks.HasTasks);
            window.UpdateLayout();
            var sticker = window.Find<TasksStickerView>()!;
            Assert.True(sticker.IsEffectivelyVisible);
            Assert.Equal(2, supervisor.Count(Methods.SessionTasks)); // уведомление без payload — за списком сходили снова
            Assert.NotNull(sticker.VisibleText("Задачи"));
            Assert.NotNull(sticker.VisibleText("1/3"));
            Assert.NotNull(sticker.VisibleText("1"));
            Assert.NotNull(sticker.VisibleText("Делаю вторую")); // идущая — activeForm
            Assert.NotNull(sticker.VisibleText("Третья"));
            Assert.Null(sticker.VisibleText("Первая")); // выполненная — только счётчиком
            var stickerBounds = sticker.TranslatePoint(default, window)!.Value;
            var composerTop = window.Find<ComposerView>()!.TranslatePoint(default, window)!.Value;
            Assert.True(stickerBounds.Y < composerTop.Y && stickerBounds.Y > composerTop.Y - 200, "стикер — непосредственно над композером");
            window.Snapshot("r06-tasks");

            window.Click(sticker.Find<Button>(button => button.Command == session.Tasks.ToggleCommand)!);
            window.UpdateLayout();
            Assert.False(session.Tasks.IsExpanded);
            Assert.True(sticker.IsEffectivelyVisible); // шапка осталась
            Assert.NotNull(sticker.VisibleText("1/3"));
            Assert.False(sticker.Find<TextBlock>(block => block.Text == "Делаю вторую")!.IsEffectivelyVisible); // список свёрнут
            window.Snapshot("r06-tasks-collapsed");

            supervisor.On(Methods.SessionTasks, """{"tasks":[]}""");
            supervisor.Notify(Methods.SessionTasksChanged, """{"sessionId":"s_1"}""");
            await Ui.UntilAsync(() => !session.Tasks.HasTasks);
            window.UpdateLayout();
            Assert.False(window.Find<TasksStickerView>()?.IsEffectivelyVisible ?? false);
        });
    }
}
