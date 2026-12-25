using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Rharness.Desktop.Views.Home;

namespace Rharness.Desktop.Tests;

/// <summary>Транскрипт: печатающийся текст с мигающим курсором, появление элементов (анимация заканчивается в непрозрачности).</summary>
public sealed partial class TranscriptViewTests : HeadlessTest
{
    [Fact]
    public async Task Streaming_text_shows_caret_at_its_end_until_turn_ends()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            supervisor.Event("s_1", 2, "textDelta", """{"text":"Привет, "}""");
            await Ui.SettleAsync(app);
            window.UpdateLayout();

            var text = window.Find<TextBlock>(block => block.Inlines is { } inlines && inlines.OfType<Run>().Any(run => run.Text == "Привет, "))!;
            var caret = text.Find<Border>(border => border.Classes.Contains("caret"))!;
            Assert.True(caret.IsEffectivelyVisible); // курсор в конце текста, пока идёт стриминг
            Assert.True(session.IsRunning);
            window.Snapshot("home-streaming");

            supervisor.Event("s_1", 3, "textDelta", """{"text":"мир"}""");
            supervisor.Event("s_1", 4, "turnEnd", """{"durationMs":1200,"stopReason":"endTurn"}""");
            await Ui.SettleAsync(app);
            window.UpdateLayout();
            Assert.False(caret.IsEffectivelyVisible); // ход кончился — курсор ушёл
            Assert.NotNull(window.VisibleRunText("Привет, мир")); // тот же элемент — текст дорос, склейка дельт
            Assert.Single(session.Transcript.OfType<Rharness.Presentation.Session.AssistantTextItem>());
        });
    }

    [Fact]
    public async Task Transcript_items_appear_opaque_after_entrance_animation()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            supervisor.Event("s_1", 2, "textDelta", """{"text":"Ответ"}""");
            await Ui.SettleAsync(app);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(120); // анимация появления 180 мс — закончилась
            window.UpdateLayout();
            var items = window.Find<ItemsControl>(control => ReferenceEquals(control.ItemsSource, session.Transcript))!;
            Assert.All(items.All<Avalonia.Controls.Presenters.ContentPresenter>(), presenter => Assert.Equal(1.0, presenter.Opacity));
            var text = window.Find<TextBlock>(block => block.Classes.Contains("enter") && block.IsEffectivelyVisible)!;
            Assert.Equal(1.0, text.Opacity); // FillMode Forward держит конечное состояние
            Assert.Equal(0.0, ((Avalonia.Media.TranslateTransform)text.RenderTransform!).Y);
        });
    }
}
