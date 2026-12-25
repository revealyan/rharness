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
/// Обновление в UI (задача 15): карточка внизу сайдбара «Доступна версия X → Обновить» (только когда есть что предложить),
/// вкладка «О программе» с версией, проверкой и перезапуском; без установщика — пояснение и без кнопок; живая сессия — вопрос.
/// </summary>
public sealed class UpdateViewTests : HeadlessTest
{
    private const string OneSession =
        """{"sessions":[{"sessionId":"s_1","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","state":"idle","waitingForApproval":false,"createdAt":"2026-12-21T13:00:00.000Z","lastEventAt":"2026-12-21T14:00:00.000Z"}]}""";

    private IReadOnlyList<Button> VisibleUpdateButtons(Avalonia.Controls.Window window, AppViewModel app) =>
        window.All<Button>(button => button.Command == app.Update.UpdateCommand && button.IsEffectivelyVisible);

    [Fact]
    public async Task Sidebar_shows_update_card_only_when_update_is_available()
    {
        var updater = new StubUpdater();
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            window.UpdateLayout();
            Assert.NotNull(window.Find<UpdateCardView>());
            Assert.Empty(VisibleUpdateButtons(window, app)); // ещё не проверяли — карточки нет
            Assert.Null(window.VisibleText("Доступна версия 0.1.1"));

            await app.Update.CheckCommand.ExecuteAsync();
            await Ui.UntilAsync(() => app.Update.IsAvailable);
            window.UpdateLayout();

            Assert.NotNull(window.VisibleText("Доступна версия 0.1.1"));
            var button = Assert.Single(VisibleUpdateButtons(window, app));
            Assert.Equal("Обновить", button.Content);
            window.Snapshot("home-update-card");

            window.Click(button);
            await Ui.UntilAsync(() => updater.Restarts == 1); // живых сессий нет — скачало и перезапустило
            Assert.Equal(UpdateState.ReadyToRestart, app.Update.State);
        }, updater);
    }

    [Fact]
    public async Task About_tab_shows_version_check_status_and_restart_button()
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
            Assert.Contains("Velopack", about.InstallText);
            Assert.NotNull(window.VisibleText("Обновления не проверялись."));

            window.Click(window.Button(app.Update.CheckCommand));
            await Ui.UntilAsync(() => app.Update.State == UpdateState.Available);
            window.UpdateLayout();
            Assert.NotNull(window.VisibleText("Доступна версия 0.1.1."));
            Assert.Null(window.VisibleText("Продолжить"));
            window.Snapshot("settings-about");

            window.Click(Assert.Single(VisibleUpdateButtons(window, app))); // кнопка вкладки: карточка сайдбара на другой странице скрыта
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
            Assert.Empty(VisibleUpdateButtons(window, app));
            window.Snapshot("settings-about-zip");
        });
    }

    [Fact]
    public async Task Live_sessions_turn_restart_into_confirmation()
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
            Assert.NotNull(window.VisibleText("Живые сессии умрут после перезапуска. Продолжить?"));
            Assert.True(window.Button(app.Update.ConfirmCommand).IsEffectivelyVisible);
            Assert.Empty(VisibleUpdateButtons(window, app)); // «Обновить» спрятан, пока не решили
            window.Snapshot("home-update-confirm");

            window.Click(window.Button(app.Update.ConfirmCommand));
            await Ui.UntilAsync(() => updater.Restarts == 1);
        }, updater);
    }
}
