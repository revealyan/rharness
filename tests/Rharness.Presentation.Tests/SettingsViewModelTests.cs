using Rharness.Presentation.Settings;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Настройки · Аккаунты (features 1.1–1.5): обнаружить → список с типом/статусом/маской; проверить; войти и дождаться окончания.</summary>
public partial class SettingsViewModelTests
{
    internal const string Accounts =
        """{"accounts":[{"id":"claude:oauth","harness":"claude","name":"Claude Code (OAuth)","kind":"native","source":"config","status":"valid","detail":"C:\\Users\\me\\.claude\\.credentials.json"},{"id":"claude:apiKey","harness":"claude","name":"Claude Code (ANTHROPIC_API_KEY)","kind":"apiKey","source":"env","status":"unknown","detail":"переменная окружения ANTHROPIC_API_KEY"}]}""";

    [Fact]
    public async Task Аккаунты_Обнаружить_СписокСТипомСтатусомИМаской()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.AccountsDetect, Accounts);
            s.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeInstalled);
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var tab = app.Settings!.Accounts;
        Assert.Equal(tab, app.Settings.SelectedTab); // первый запуск открывает вкладку Аккаунты

        await tab.DetectCommand.ExecuteAsync();

        Assert.Null(tab.Error);
        Assert.Equal("Найдено: 2 аккаунта", tab.StatusText);
        var (oauth, key) = (tab.Accounts[0], tab.Accounts[1]);
        Assert.Equal(("OAuth", "родной конфиг", "рабочий", string.Empty), (oauth.KindText, oauth.SourceText, oauth.StatusText, oauth.Mask));
        Assert.Equal(("API-ключ", "переменная окружения", "не проверен", "••••"), (key.KindText, key.SourceText, key.StatusText, key.Mask));
        Assert.Equal("C:\\Users\\me\\.claude\\.credentials.json", oauth.Detail);
        Assert.True(oauth.HarnessInstalled);
        Assert.Equal("claude", PresentationTest.Params(supervisor.Request(Methods.AccountsDetect), ProtocolJson.Wire.AccountsDetectParams).Harness);
    }

    [Fact]
    public async Task Аккаунты_Проверить_СтатусПояснениеВремя()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.AccountsDetect, Accounts);
            s.On(Methods.AccountsValidate, """{"status":"invalid","detail":"401 Unauthorized","checkedAt":"2026-12-21T14:00:00.123Z"}""");
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var tab = app.Settings!.Accounts;
        await tab.DetectCommand.ExecuteAsync();
        var key = tab.Accounts[1];
        var changed = 0;
        tab.Changed += () => changed++;

        await key.ValidateCommand.ExecuteAsync();

        Assert.Equal("claude:apiKey", PresentationTest.Params(supervisor.Request(Methods.AccountsValidate), ProtocolJson.Wire.AccountsValidateParams).AccountId);
        Assert.Equal(AccountStatus.Invalid, key.Status);
        Assert.Equal(("протух", "401 Unauthorized"), (key.StatusText, key.Detail));
        Assert.StartsWith("проверен ", key.CheckedText);
        Assert.Equal(1, changed); // «готово» надо пересчитать
        await app.ReadinessRefresh;
    }

    [Fact]
    public async Task Аккаунты_Войти_ЖдётLoginFinished_ПотомDetectСнова()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.AccountsLogin, """{"loginId":"l_1"}""");
            s.On(Methods.AccountsDetect, Accounts);
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var tab = app.Settings!.Accounts;
        var detected = supervisor.Count(Methods.AccountsDetect); // один — при подключении, из коробки
        Assert.Equal(1, detected);

        var loggingIn = tab.LoginCommand.ExecuteAsync();
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.True(tab.IsLoggingIn);
        Assert.False(tab.LoginCommand.CanExecute);
        Assert.StartsWith("Открыто окно входа", tab.LoginStatusText);
        Assert.Equal("claude", PresentationTest.Params(supervisor.Request(Methods.AccountsLogin), ProtocolJson.Wire.AccountsLoginParams).Harness);

        supervisor.Notify(Methods.AccountsLoginFinished, """{"loginId":"l_1","harness":"claude","outcome":"cancelled"}""");
        await loggingIn.WaitAsync(PresentationTest.Timeout, PresentationTest.Ct);
        Assert.Equal("Окно входа закрыто без входа", tab.LoginStatusText);
        Assert.False(tab.IsLoggingIn);
        Assert.Equal(detected, supervisor.Count(Methods.AccountsDetect)); // без входа ничего не ищем

        loggingIn = tab.LoginCommand.ExecuteAsync();
        await PresentationTest.BarrierAsync(app.Client!);
        supervisor.Notify(Methods.AccountsLoginFinished, """{"loginId":"l_2","harness":"claude","outcome":"loggedIn","accountId":"claude:oauth"}""");
        await loggingIn.WaitAsync(PresentationTest.Timeout, PresentationTest.Ct);
        Assert.Equal("Вход выполнен", tab.LoginStatusText);
        Assert.Equal(detected + 1, supervisor.Count(Methods.AccountsDetect)); // feature 1.4: ловим «готово», detect снова
        Assert.Equal(2, tab.Accounts.Count);
    }

    [Fact]
    public async Task Аккаунты_ХарнесНеУстановлен_УстановитьПереключаетНаВкладкуХарнесов()
    {
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.AccountsDetect, Accounts)); // статус по умолчанию: ничего не установлено
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var settings = app.Settings!;
        await settings.Accounts.DetectCommand.ExecuteAsync();
        var oauth = settings.Accounts.Accounts[0];
        Assert.False(oauth.HarnessInstalled);

        await oauth.InstallHarnessCommand.ExecuteAsync();
        await PresentationTest.BarrierAsync(app.Client!); // установка запущена без ожидания — ждём, пока запрос дойдёт

        Assert.Equal(settings.Harnesses, settings.SelectedTab);
        Assert.Equal(1, supervisor.Count(Methods.HarnessesInstall));
    }
}
