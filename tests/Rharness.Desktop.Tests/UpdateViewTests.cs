using Avalonia.Controls;
using Rharness.Desktop.Views;
using Rharness.Desktop.Views.Home;
using Rharness.Desktop.Views.Settings;
using Rharness.Presentation;
using Rharness.Presentation.Updates;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Фиктивный обновлятор: проверка возвращает 0.1.1, загрузка мгновенная, перезапуск считает вызовы.</summary>
internal sealed class StubUpdater : IUpdater
{
    public bool IsInstalled { get; set; } = true;

    public string CurrentVersion => "0.1.0";

    public AvailableUpdate? PendingUpdate => null;

    public int Restarts { get; private set; }

    public Task<AvailableUpdate?> CheckAsync(CancellationToken ct = default) => Task.FromResult<AvailableUpdate?>(new AvailableUpdate("0.1.1"));

    public Task DownloadAsync(AvailableUpdate update, IProgress<int> progress, CancellationToken ct = default)
    {
        progress.Report(100);
        return Task.CompletedTask;
    }

    public void ApplyAndRestart() => Restarts++;
}

/// <summary>
/// Обновление в UI (features 5.5): карточка внизу сайдбара «Пришла обнова X» с «Обновить» / «Напомнить позже» / «Пропустить эту версию»
/// (только когда есть что предложить), тост поверх окна, вкладка «О программе» с версией, чекбоксом автопроверки и «Обновить»;
/// без установщика — пояснение и без кнопок; живая сессия — вопрос с числом. Решения и тост после рестарта — .Decisions.
/// </summary>
public sealed partial class UpdateViewTests : HeadlessTest
{
    private const string OneSession =
        """{"sessions":[{"sessionId":"s_1","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","state":"idle","waitingForApproval":false,"createdAt":"2026-12-21T13:00:00.000Z","lastEventAt":"2026-12-21T14:00:00.000Z"}]}""";

    private IReadOnlyList<Button> VisibleButtons(Avalonia.Controls.Window window, System.Windows.Input.ICommand command) =>
        window.All<Button>(button => button.Command == command && button.IsEffectivelyVisible);

    private static IReadOnlyList<TextBlock> VisibleTexts(Avalonia.Controls.Window window, string text) =>
        window.All<TextBlock>(block => block.IsEffectivelyVisible && block.Text == text);

    /// <summary>Сам UserControl карточки/тоста всегда в дереве — видимость несёт его корневой Border (класс card).</summary>
    private static bool CardVisible(Avalonia.Controls.Window window) =>
        window.Find<UpdateCardView>()!.Find<Border>(border => border.Classes.Contains("card"))!.IsEffectivelyVisible;

    private static bool ToastVisible(Avalonia.Controls.Window window) =>
        window.Find<UpdateToastView>()!.Find<Border>(border => border.Classes.Contains("card"))!.IsEffectivelyVisible;

    private static Button AboutButton(Avalonia.Controls.Window window, System.Windows.Input.ICommand command) =>
        Assert.Single(window.Find<AboutTabView>()!.All<Button>(button => button.Command == command && button.IsEffectivelyVisible));

    [Fact]
    public async Task Sidebar_shows_update_card_with_three_buttons_and_toast_only_when_update_is_ready()
    {
        var updater = new StubUpdater();
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            window.UpdateLayout();
            Assert.NotNull(window.Find<UpdateCardView>());
            Assert.Empty(VisibleButtons(window, app.Update.UpdateCommand)); // ещё не проверяли — карточки нет
            Assert.Null(window.VisibleText("Пришла обнова 0.1.1"));
            Assert.Empty(VisibleTexts(window, "Обновлено до 0.1.0"));

            await app.Update.CheckCommand.ExecuteAsync(); // нашёл — скачал сам
            await Ui.UntilAsync(() => app.Update.IsAvailable);
            window.UpdateLayout();

            Assert.Equal(UpdateState.ReadyToRestart, app.Update.State);
            Assert.NotNull(window.VisibleText("Пришла обнова 0.1.1"));
            Assert.Equal(["Обновить", "Обновить"], VisibleButtons(window, app.Update.UpdateCommand).Select(button => button.Content)); // карточка и тост
            Assert.Equal("Напомнить позже", Assert.Single(VisibleButtons(window, app.Update.RemindLaterCommand)).Content);
            Assert.Equal("Пропустить эту версию", Assert.Single(VisibleButtons(window, app.Update.SkipVersionCommand)).Content);
            Assert.NotNull(window.VisibleText("ОБНОВЛЕНИЕ"));
            Assert.Equal(2, VisibleTexts(window, "Пришла обнова 0.1.1").Count); // карточка в сайдбаре и тост поверх окна
            Assert.Equal("Обновить", window.Find<UpdateToastView>()!.Find<Button>(button => button.IsEffectivelyVisible && button.Command == app.Update.UpdateCommand)!.Content);
            window.Snapshot("home-update-card");

            window.Click(window.Button(app.Update.UpdateCommand));
            await Ui.UntilAsync(() => updater.Restarts == 1); // живых сессий нет — перезапустило
            Assert.Equal(UpdateState.ReadyToRestart, app.Update.State);
        }, updater);
    }

    [Fact]
    public async Task About_tab_shows_version_autorun_checkbox_status_and_update_button()
    {
        var updater = new StubUpdater();
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await SettingsAsync(supervisor, async (app, window) =>
        {
            var about = app.Settings!.About;
            Assert.Equal("О программе", about.Title);
            await app.OpenSettings(about);
            window.UpdateLayout();
            Assert.True(window.Find<AboutTabView>()!.IsEffectivelyVisible);
            Assert.Equal(("0.1.0", true), (about.VersionText, about.HasUpdater));
            Assert.Contains("GitHub Releases", about.InstallText);
            Assert.NotNull(window.VisibleText("Обновления не проверялись."));
            var autoRun = window.Find<CheckBox>(box => box.IsEffectivelyVisible);
            Assert.Equal(true, autoRun!.IsChecked);
            window.Snapshot("settings-about");

            window.Click(window.Button(app.Update.CheckCommand));
            await Ui.UntilAsync(() => app.Update.State == UpdateState.ReadyToRestart);
            window.UpdateLayout();
            Assert.NotNull(window.VisibleText("Версия 0.1.1 скачана — готово к перезапуску."));
            Assert.Null(window.VisibleText("Отмена"));
            Assert.Equal("Обновить", AboutButton(window, app.Update.UpdateCommand).Content); // карточка сайдбара на другой странице скрыта; тост — поверх

            window.Click(AboutButton(window, app.Update.UpdateCommand)); // не первый по дереву (карточка скрытой главной), а видимый
            await Ui.UntilAsync(() => updater.Restarts == 1);
            Assert.False(app.Update.ConfirmBeforeRestart); // сессий нет — без вопроса
        }, updater);
    }

    [Fact]
    public async Task Without_installer_about_tab_explains_and_hides_buttons()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await SettingsAsync(supervisor, async (app, window) =>
        {
            var about = app.Settings!.About;
            await app.OpenSettings(about);
            window.UpdateLayout();

            Assert.False(app.Update.IsInstalled);
            Assert.Contains("без установщика", about.InstallText);
            Assert.Equal("Запущено не из установленной копии — обновления недоступны.", app.Update.StatusText);
            Assert.False(window.Button(app.Update.CheckCommand).IsEffectivelyEnabled);
            Assert.Empty(VisibleButtons(window, app.Update.UpdateCommand));
            window.Snapshot("settings-about-zip");
        });
    }

    [Fact]
    public async Task Live_sessions_turn_restart_into_confirmation_with_count()
    {
        var updater = new StubUpdater();
        var supervisor = SessionScenario.Supervisor(fake => fake.On(Methods.SessionList, OneSession));
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            await app.Update.CheckCommand.ExecuteAsync();
            await Ui.UntilAsync(() => app.Update.IsAvailable);
            window.UpdateLayout();
            window.Click(window.Button(app.Update.UpdateCommand));
            await Ui.UntilAsync(() => app.Update.ConfirmBeforeRestart);
            window.UpdateLayout();

            Assert.Equal(0, updater.Restarts);
            Assert.NotNull(window.VisibleText("Живых сессий: 1 — при обновлении они будут закрыты. Обновить?"));
            Assert.True(window.Button(app.Update.ConfirmCommand).IsEffectivelyVisible);
            Assert.True(window.Button(app.Update.CancelRestartCommand).IsEffectivelyVisible);
            Assert.Empty(VisibleButtons(window, app.Update.UpdateCommand)); // «Обновить» спрятан, пока не решили
            Assert.Empty(VisibleButtons(window, app.Update.RemindLaterCommand));
            window.Snapshot("home-update-confirm");

            window.Click(window.Button(app.Update.ConfirmCommand));
            await Ui.UntilAsync(() => updater.Restarts == 1);
        }, updater);
    }
}
