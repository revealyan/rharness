using Avalonia.Controls;
using Avalonia.VisualTree;
using Rharness.Desktop.Controls;
using Rharness.Desktop.Views.Settings;
using Rharness.Presentation.Settings;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Экран настроек (кадры B/C/D): строки по view-model, команды с кнопок, навигация вкладок, прогресс установки.</summary>
public sealed partial class SettingsViewTests : HeadlessTest
{
    [Fact]
    public async Task Accounts_tab_renders_rows_from_view_model()
    {
        var supervisor = new FakeSupervisor(fake =>
        {
            fake.On(Methods.AccountsList, FakeSupervisor.ClaudeAccount);
            fake.On(Methods.AccountsDetect, FakeSupervisor.ClaudeAccount); // подключение ищет аккаунты само
            fake.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeNotInstalled);
        });
        await using var _ = supervisor;
        await SettingsAsync(supervisor, async (app, window) =>
        {
            var accounts = app.Settings!.Accounts;
            await app.OpenSettings(accounts);
            window.UpdateLayout();
            Assert.True(window.Find<AccountsTabView>()!.IsEffectivelyVisible);
            Assert.NotNull(window.Find<TextBlock>(text => text.Text == "Claude Code (OAuth)"));
            Assert.NotNull(window.Find<TextBlock>(text => text.Text == "рабочий"));
            Assert.NotNull(window.Find<TextBlock>(text => text.Text is { } value && value.EndsWith("родной конфиг")));
            Assert.True(window.Button(accounts.Accounts[0].InstallHarnessCommand).IsEffectivelyVisible); // харнес не установлен
            window.Snapshot("settings-accounts");
        });
    }

    /// <summary>Баг-лист 8: аккаунты ищутся при подключении — строки появляются без кнопки «Обнаружить»; кнопка ищет ещё раз.</summary>
    [Fact]
    public async Task Connect_runs_detect_itself_and_rows_appear_detect_button_runs_it_again()
    {
        var supervisor = new FakeSupervisor(fake => fake.On(Methods.AccountsDetect, FakeSupervisor.ClaudeAccount));
        await using var _ = supervisor;
        await SettingsAsync(supervisor, async (app, window) =>
        {
            var accounts = app.Settings!.Accounts;
            await Ui.UntilAsync(() => accounts.Accounts.Count == 1 && !accounts.IsBusy);
            await Ui.SettleAsync(app);
            window.UpdateLayout();
            Assert.Equal(1, supervisor.Count(Methods.AccountsDetect)); // один — при подключении
            Assert.Equal("Найдено: 1 аккаунт", accounts.StatusText);
            Assert.NotNull(window.Find<TextBlock>(text => text.Text == "Claude Code (OAuth)" && text.IsEffectivelyVisible));
            Assert.Empty(window.All<TextBlock>(text => text.Text == "Аккаунтов пока нет" && text.IsEffectivelyVisible));

            window.Click(window.Button(accounts.DetectCommand));
            await Ui.UntilAsync(() => supervisor.Count(Methods.AccountsDetect) == 2 && !accounts.IsBusy);
            await Ui.SettleAsync(app);
            Assert.Single(accounts.Accounts); // те же аккаунты — без дублей
        });
    }

    [Fact]
    public async Task Install_from_account_switches_to_harnesses_and_installs()
    {
        var supervisor = new FakeSupervisor(fake =>
        {
            fake.On(Methods.AccountsList, FakeSupervisor.ClaudeAccount);
            fake.On(Methods.AccountsDetect, FakeSupervisor.ClaudeAccount);
            fake.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeNotInstalled);
            fake.On(Methods.HarnessesInstall, FakeSupervisor.ClaudeInstallResult);
        });
        await using var _ = supervisor;
        await SettingsAsync(supervisor, async (app, window) =>
        {
            var settings = app.Settings!;
            var claude = settings.Harnesses.Harnesses[0];

            window.Click(window.Button(settings.Accounts.Accounts[0].InstallHarnessCommand));
            await supervisor.WaitFor(Methods.HarnessesInstall);
            await Ui.UntilAsync(() => claude.State == HarnessState.Installed && !claude.IsInstalling);
            await Ui.SettleAsync(app);
            window.UpdateLayout();

            Assert.Same(settings.Harnesses, settings.SelectedTab);
            Assert.True(window.Find<HarnessesTabView>()!.IsEffectivelyVisible);
            Assert.NotNull(window.Find<TextBlock>(text => text.Text == "установлен · 2.1.354"));
            Assert.Empty(window.All<Button>(button => button.Command == claude.InstallCommand && button.IsEffectivelyVisible)); // «Установить» ушла
            window.Snapshot("settings-harnesses");
        });
    }

    [Fact]
    public async Task Nav_click_switches_tab_content()
    {
        var supervisor = new FakeSupervisor(fake => fake.On(Methods.EnvDetect, FakeSupervisor.Tools));
        await using var _ = supervisor;
        await SettingsAsync(supervisor, async (app, window) =>
        {
            window.UpdateLayout();
            var environment = window.Find<TextBlock>(text => text.Text == "Окружение")?.FindAncestorOfType<ListBoxItem>() ?? throw new InvalidOperationException("Пункт навигации «Окружение» не найден");
            window.Click(environment);

            Assert.Same(app.Settings!.Environment, app.Settings.SelectedTab);
            window.UpdateLayout();
            Assert.True(window.Find<EnvironmentTabView>()!.IsEffectivelyVisible);
            Assert.Null(window.Find<AccountsTabView>()); // контент вкладки один — прежний ушёл из дерева
            Assert.NotNull(window.Find<TextBlock>(text => text.Text == "2.53"));
            Assert.NotNull(window.Find<TextBlock>(text => text.Text == "winget install uv"));
            window.Snapshot("settings-environment");
        });
    }

    [Fact]
    public async Task Harness_install_shows_progress_line_until_done()
    {
        var supervisor = new FakeSupervisor(fake =>
        {
            fake.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeNotInstalled);
            fake.On(Methods.HarnessesInstall, request =>
            {
                fake.Notify(Methods.HarnessesInstallProgress, """{"harness":"claude","phase":"download","receivedBytes":4500,"totalBytes":10000,"message":"зеркало npm"}""");
                return null; // ответ — потом, из теста
            });
        });
        await using var _ = supervisor;
        await SettingsAsync(supervisor, async (app, window) =>
        {
            var claude = app.Settings!.Harnesses.Harnesses[0];
            await app.OpenSettings(app.Settings.Harnesses);
            window.Click(window.Button(claude.InstallCommand));
            var request = await supervisor.WaitFor(Methods.HarnessesInstall);
            await Ui.UntilAsync(() => claude.ProgressPercent == 40);
            await Ui.SettleAsync(app);
            window.UpdateLayout();

            Assert.True(claude.IsInstalling);
            var line = window.Find<ProgressLine>(candidate => candidate.IsEffectivelyVisible); // в сайдбаре есть скрытая полоса карточки обновления
            Assert.NotNull(line);
            Assert.True(line!.IsEffectivelyVisible);
            Assert.Equal(40, line.Percent);
            Assert.Equal("загрузка · 40%", line.Text);
            window.Snapshot("settings-install-progress");

            supervisor.Reply(request, FakeSupervisor.ClaudeInstallResult);
            await Ui.UntilAsync(() => !claude.IsInstalling);
            await Ui.SettleAsync(app);
            Assert.Equal(HarnessState.Installed, claude.State);
            Assert.Equal(100, claude.ProgressPercent);
        });
    }
}
