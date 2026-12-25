using Avalonia.Controls;
using Rharness.Desktop.Views;
using Rharness.Presentation;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Окно целиком: открытие, баннер первого запуска (features 0.1–0.3), переход в настройки и обратно, ошибка соединения.</summary>
public sealed class MainWindowTests : HeadlessTest
{
    [Fact]
    public async Task Opens_with_first_run_banner_when_nothing_configured()
    {
        var supervisor = new FakeSupervisor(); // accounts/list пуст → «нет аккаунта»
        await using var _ = supervisor;
        await OnUiAsync(async () =>
        {
            var (app, window) = await ConnectAsync(supervisor);

            var banner = window.Find<FirstRunView>();
            Assert.NotNull(banner);
            Assert.True(banner!.IsEffectivelyVisible);
            Assert.NotNull(window.Find<TextBlock>(text => text.Text == app.FirstRunMessage));
            Assert.Contains("нет аккаунта", app.FirstRunMessage);
            Assert.False(window.Find<SettingsView>()!.IsEffectivelyVisible);
            window.Snapshot("first-run");
            return true;
        });
    }

    [Fact]
    public async Task Open_settings_button_switches_page_and_hides_banner()
    {
        var supervisor = new FakeSupervisor();
        await using var _ = supervisor;
        await OnUiAsync(async () =>
        {
            var (app, window) = await ConnectAsync(supervisor);

            window.Click(window.Button(app.GoToSettingsCommand));

            Assert.Equal(AppPage.Settings, app.Page);
            Assert.True(window.Find<SettingsView>()!.IsEffectivelyVisible);
            Assert.False(window.Find<FirstRunView>()!.IsEffectivelyVisible);
            Assert.Same(app.Settings!.Accounts, app.Settings.SelectedTab); // баннер ведёт на вкладку «Аккаунты»
            window.Snapshot("settings");
            return true;
        });
    }

    [Fact]
    public async Task Back_button_returns_home_with_banner_still_there()
    {
        var supervisor = new FakeSupervisor();
        await using var _ = supervisor;
        await OnUiAsync(async () =>
        {
            var (app, window) = await ConnectAsync(supervisor);
            await app.OpenSettings();

            window.Click(window.Button(app.GoHomeCommand));

            Assert.Equal(AppPage.Home, app.Page);
            Assert.True(window.Find<FirstRunView>()!.IsEffectivelyVisible);
            return true;
        });
    }

    [Fact]
    public async Task Dismiss_banner_shows_empty_home()
    {
        var supervisor = new FakeSupervisor();
        await using var _ = supervisor;
        await OnUiAsync(async () =>
        {
            var (app, window) = await ConnectAsync(supervisor);

            window.Click(window.Button(app.DismissBannerCommand));

            Assert.True(app.BannerDismissed);
            Assert.False(app.ShowFirstRunBanner);
            Assert.False(window.Find<FirstRunView>()!.IsEffectivelyVisible);
            Assert.True(window.Find<HomeView>()!.IsEffectivelyVisible);
            window.Snapshot("home");
            return true;
        });
    }

    [Fact]
    public async Task Configured_app_has_no_banner()
    {
        var supervisor = new FakeSupervisor(fake =>
        {
            fake.On(Methods.AccountsList, FakeSupervisor.ClaudeAccount);
            fake.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeInstalled);
        });
        await using var _ = supervisor;
        await OnUiAsync(async () =>
        {
            var (app, window) = await ConnectAsync(supervisor);

            Assert.True(app.IsConfigured);
            Assert.False(app.ShowFirstRunBanner);
            Assert.False(window.Find<FirstRunView>()!.IsEffectivelyVisible);
            return true;
        });
    }

    [Fact]
    public async Task Failed_connection_shows_error_and_retry()
    {
        // handshake отвечает ошибкой — подключение падает сразу, текст ошибки — на экран соединения
        var supervisor = new FakeSupervisor(fake => fake.On(Methods.Initialize, request => RpcMessage.Failure(request.Id, new RpcError(-32000, "supervisor broken"))));
        await using var _ = supervisor;
        await OnUiAsync(async () =>
        {
            var app = new AppViewModel(new FakeSupervisorFactory(supervisor), new UiDispatcher());
            var window = new MainWindow(app);
            window.Show();
            await app.ConnectAsync();
            await Ui.Flush(); // ошибка ставится через IUiDispatcher.Post

            Assert.Equal(ConnectionState.Failed, app.ConnectionState);
            Assert.False(string.IsNullOrEmpty(app.ConnectionError));
            Assert.NotNull(window.Find<TextBlock>(text => text.Text == app.ConnectionError));
            Assert.True(window.Button(app.ReconnectCommand).IsEffectivelyVisible);
            Assert.False(window.Find<FirstRunView>()!.IsEffectivelyVisible);
            window.Snapshot("connection-failed");
            return true;
        });
    }

    /// <summary>Подключённое приложение в показанном окне (после пересчёта «готово»).</summary>
    private static async Task<(AppViewModel App, MainWindow Window)> ConnectAsync(FakeSupervisor supervisor)
    {
        var app = new AppViewModel(new FakeSupervisorFactory(supervisor), new UiDispatcher());
        var window = new MainWindow(app);
        window.Show();
        await app.ConnectAsync();
        await Ui.SettleAsync(app);
        Assert.Equal(ConnectionState.Connected, app.ConnectionState);
        return (app, window);
    }
}
