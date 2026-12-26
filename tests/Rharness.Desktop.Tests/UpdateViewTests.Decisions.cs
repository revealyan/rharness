using Avalonia.Controls;
using Rharness.Desktop.Views;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation.Updates;

namespace Rharness.Desktop.Tests;

/// <summary>
/// Решения и тост в окне (features 5.5): «Напомнить позже» и «Пропустить эту версию» убирают карточку и тост (настройки
/// в памяти); после рестарта ради обновления тост «Обновлено до X» рендерится один раз и закрывается крестиком.
/// </summary>
public sealed partial class UpdateViewTests
{
    [Fact]
    public async Task Remind_later_hides_card_and_toast_but_keeps_update_button_in_about()
    {
        var updater = new StubUpdater();
        var settings = new MemoryClientSettingsStore();
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            await app.Update.CheckCommand.ExecuteAsync();
            await Ui.UntilAsync(() => app.Update.IsAvailable);
            window.UpdateLayout();
            Assert.Equal(2, VisibleTexts(window, "Пришла обнова 0.1.1").Count);

            window.Click(window.Button(app.Update.RemindLaterCommand));
            await Ui.UntilAsync(() => !app.Update.IsAvailable);
            window.UpdateLayout();

            Assert.NotNull(settings.Settings.RemindAfterUtc);
            Assert.Equal(UpdateState.ReadyToRestart, app.Update.State);
            Assert.False(CardVisible(window));
            Assert.False(ToastVisible(window));
            Assert.Empty(VisibleTexts(window, "Пришла обнова 0.1.1"));

            await app.OpenSettings(app.Settings!.About); // на вкладке «О программе» обновить всё ещё можно
            window.UpdateLayout();
            Assert.NotNull(window.VisibleText("Версия 0.1.1 скачана — напомним через день."));
            window.Click(AboutButton(window, app.Update.UpdateCommand));
            await Ui.UntilAsync(() => updater.Restarts == 1);
        }, updater, settings);
    }

    [Fact]
    public async Task Skip_version_hides_card_and_about_tab_explains()
    {
        var updater = new StubUpdater();
        var settings = new MemoryClientSettingsStore();
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            await app.Update.CheckCommand.ExecuteAsync();
            await Ui.UntilAsync(() => app.Update.IsAvailable);
            window.UpdateLayout();

            window.Click(window.Button(app.Update.SkipVersionCommand));
            await Ui.UntilAsync(() => app.Update.State == UpdateState.UpToDate);
            window.UpdateLayout();

            Assert.Equal("0.1.1", settings.Settings.SkippedVersion);
            Assert.False(CardVisible(window));
            Assert.Empty(VisibleTexts(window, "Пришла обнова 0.1.1"));

            await app.OpenSettings(app.Settings!.About);
            window.UpdateLayout();
            Assert.NotNull(window.VisibleText("У вас последняя версия. Версия 0.1.1 пропущена — до следующей."));
            Assert.Empty(VisibleButtons(window, app.Update.UpdateCommand));
            window.Snapshot("settings-about-skipped");
        }, updater, settings);
    }

    [Fact]
    public async Task After_restart_updated_toast_shows_once_and_closes_by_cross()
    {
        var settings = new MemoryClientSettingsStore(new ClientSettings { UpdatedToVersion = "0.1.0" }); // StubUpdater говорит, что мы 0.1.0
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            window.UpdateLayout();

            Assert.Equal("Обновлено до 0.1.0", app.Update.ToastText);
            Assert.NotNull(window.VisibleText("Обновлено до 0.1.0"));
            Assert.Null(settings.Settings.UpdatedToVersion); // флаг стёрт
            Assert.False(CardVisible(window));
            Assert.Empty(VisibleButtons(window, app.Update.UpdateCommand)); // без кнопки действия
            window.Snapshot("home-update-toast");

            window.Click(window.Button(app.Update.DismissToastCommand));
            await Ui.UntilAsync(() => !app.Update.IsToastVisible);
            window.UpdateLayout();
            Assert.False(ToastVisible(window));
            Assert.Null(window.VisibleText("Обновлено до 0.1.0"));
        }, new StubUpdater(), settings);
    }

    [Fact]
    public async Task Auto_check_checkbox_writes_settings()
    {
        var settings = new MemoryClientSettingsStore();
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await SettingsAsync(supervisor, async (app, window) =>
        {
            await app.OpenSettings(app.Settings!.About);
            window.UpdateLayout();
            var box = window.Find<CheckBox>(check => check.IsEffectivelyVisible)!;

            box.IsChecked = false; // как клик человека
            await Ui.Flush();

            Assert.False(settings.Settings.AutoCheckUpdates);
            Assert.False(app.Update.AutoCheckEnabled);
            Assert.Equal(1, settings.Saves);
        }, new StubUpdater(), settings);
    }
}
