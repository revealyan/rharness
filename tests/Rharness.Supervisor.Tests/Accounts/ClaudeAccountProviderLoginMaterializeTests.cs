using Rharness.Supervisor.Accounts;

namespace Rharness.Supervisor.Tests.Accounts;

/// <summary>
/// Materialize: ключ — переменная со значением (плюс base URL), OAuth — убрать env-ключи; секрет не в исключениях.
/// Login: окно с командой родного входа и окружением установленного харнеса → повторный detect.
/// </summary>
public class ClaudeAccountProviderLoginMaterializeTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public void Materialize_Ключ_ПеременнаяСеЗначениемИБазовыйАдрес()
    {
        var setup = new AccountsTestSetup();
        setup.UseApiKey();
        setup.Environment.Values[ClaudeAccountProvider.BaseUrlVariable] = "https://gateway.example.com";

        var environment = setup.Provider.Materialize(AccountsTestSetup.ApiKeyAccount);

        Assert.Equal(AccountsTestSetup.ApiKey, environment["ANTHROPIC_API_KEY"]);
        Assert.Equal("https://gateway.example.com", environment["ANTHROPIC_BASE_URL"]);
        Assert.False(environment.ContainsKey(ClaudeAccountProvider.AuthTokenVariable));
    }

    [Fact]
    public void Materialize_ТокенШлюза_ОстаётсяПодСвоимИменем()
    {
        var setup = new AccountsTestSetup();
        setup.Environment.Values[ClaudeAccountProvider.AuthTokenVariable] = AccountsTestSetup.ApiKey;

        var environment = setup.Provider.Materialize(AccountsTestSetup.ApiKeyAccount);

        Assert.Equal(AccountsTestSetup.ApiKey, environment["ANTHROPIC_AUTH_TOKEN"]);
        Assert.False(environment.ContainsKey(ClaudeAccountProvider.ApiKeyVariable));
    }

    [Fact]
    public void Materialize_OAuth_ТолькоУбираетEnvКлючи()
    {
        var setup = new AccountsTestSetup();
        setup.AddOAuth();
        setup.UseApiKey();

        var environment = setup.Provider.Materialize(AccountsTestSetup.OAuthAccount);

        Assert.Equal(2, environment.Count);
        Assert.Null(environment[ClaudeAccountProvider.ApiKeyVariable]);
        Assert.Null(environment[ClaudeAccountProvider.AuthTokenVariable]);
    }

    [Fact]
    public void Materialize_КлючИсчез_ИсключениеБезСекрета()
    {
        var setup = new AccountsTestSetup();

        var exception = Assert.Throws<AccountMaterializationException>(() => setup.Provider.Materialize(AccountsTestSetup.ApiKeyAccount));

        Assert.Equal("claude:apiKey", exception.AccountId);
        Assert.Equal("Переменная окружения с ключом больше не задана.", exception.Message);
        Assert.DoesNotContain("sk-ant", exception.ToString());
    }

    [Fact]
    public void Materialize_ЧужойХарнес_Ошибка()
    {
        var setup = new AccountsTestSetup();
        setup.UseApiKey();
        var foreign = AccountsTestSetup.ApiKeyAccount with { Harness = "codex" };

        Assert.Throws<ArgumentException>(() => setup.Provider.Materialize(foreign));
    }

    [Fact]
    public async Task LoginAsync_ХарнесНеУстановлен_Провал()
    {
        var setup = new AccountsTestSetup();

        var result = await setup.Provider.LoginAsync(None);

        Assert.Equal(LoginOutcome.Failed, result.Outcome);
        Assert.Null(result.Account);
        Assert.Equal("Claude Code не установлен — открыть вход нечем.", result.Detail);
        Assert.Empty(setup.LoginWindow.Runs);
    }

    [Fact]
    public async Task LoginAsync_ОткрываетОкноСКомандойВхода_ПотомПерепроверяет()
    {
        var setup = new AccountsTestSetup();
        setup.InstallClaude();
        setup.UseApiKey();
        setup.Environment.Values[ClaudeAccountProvider.ComSpecVariable] = @"C:\Windows\system32\cmd.exe";
        setup.LoginWindow.OnRun = () =>
        {
            setup.AddOAuth();
            return Task.FromResult(new LoginWindowResult(0, null));
        };

        var result = await setup.Provider.LoginAsync(None);

        Assert.Equal(LoginOutcome.LoggedIn, result.Outcome);
        Assert.Equal("claude:oauth", result.Account!.Id);
        Assert.Null(result.Detail);
        var run = Assert.Single(setup.LoginWindow.Runs);
        Assert.Equal(@"C:\Windows\system32\cmd.exe", run.FileName);
        Assert.Equal("/c start \"rharness\" /wait \"" + setup.EntryPoint + "\" login", run.Arguments);
        Assert.Equal(setup.NodeDirectory + @";C:\Windows\system32;C:\Windows", run.Environment["PATH"]);
        Assert.Null(run.Environment[ClaudeAccountProvider.ApiKeyVariable]);
        Assert.Null(run.Environment[ClaudeAccountProvider.AuthTokenVariable]);
        Assert.Equal("1", run.Environment[ClaudeAccountProvider.DisableAutoUpdaterVariable]);
    }

    [Fact]
    public async Task LoginAsync_ОкноЗакрытоБезВхода_Отменено()
    {
        var setup = new AccountsTestSetup();
        setup.InstallClaude();

        var result = await setup.Provider.LoginAsync(None);

        Assert.Equal(LoginOutcome.Cancelled, result.Outcome);
        Assert.Null(result.Account);
        Assert.Equal("Окно входа закрыто без входа.", result.Detail);
    }

    [Fact]
    public async Task LoginAsync_ОкноНеОткрылось_ПровалСПричиной()
    {
        var setup = new AccountsTestSetup();
        setup.InstallClaude();
        setup.LoginWindow.OnRun = () => Task.FromResult(new LoginWindowResult(1, "The system cannot find the file specified."));

        var result = await setup.Provider.LoginAsync(None);

        Assert.Equal(LoginOutcome.Failed, result.Outcome);
        Assert.Equal("Окно входа не открылось (код 1): The system cannot find the file specified.", result.Detail);
    }
}
