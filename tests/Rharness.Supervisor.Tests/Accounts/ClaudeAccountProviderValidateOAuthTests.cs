using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Tests.Accounts;

/// <summary>
/// Validate OAuth: <c>claude auth status</c> запускается установленным харнесом без env-ключей и с приватным Node
/// в PATH; ответ — JSON статуса; таймаут и не-JSON — «неизвестно». Формат вывода снят с Claude Code 2.1.229.
/// </summary>
public class ClaudeAccountProviderValidateOAuthTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private const string LoggedIn = "{\n  \"loggedIn\": true,\n  \"authMethod\": \"oauth_token\",\n  \"apiProvider\": \"firstParty\"\n}";

    private const string LoggedOut = "{\n  \"loggedIn\": false,\n  \"authMethod\": \"none\",\n  \"apiProvider\": \"firstParty\"\n}";

    [Fact]
    public async Task ValidateAsync_OAuth_ХарнесНеУстановлен_Неизвестно()
    {
        var setup = new AccountsTestSetup();
        setup.AddOAuth();

        var validation = await setup.Provider.ValidateAsync(AccountsTestSetup.OAuthAccount, None);

        Assert.Equal(AccountStatus.Unknown, validation.Status);
        Assert.Equal("Claude Code не установлен — проверить вход нельзя.", validation.Detail);
        Assert.Empty(setup.Runner.Requests);
    }

    [Fact]
    public async Task ValidateAsync_OAuth_ЗапросКУстановленномуХарнесуБезEnvКлючей()
    {
        var setup = new AccountsTestSetup();
        setup.InstallClaude();
        setup.AddOAuth();
        setup.UseApiKey();
        setup.Runner.OnRun = _ => Task.FromResult(new ProcessResult(0, LoggedIn, string.Empty));

        var validation = await setup.Provider.ValidateAsync(AccountsTestSetup.OAuthAccount, None);

        Assert.Equal(AccountStatus.Valid, validation.Status);
        Assert.Equal("вход через OAuth есть в родном конфиге (oauth_token)", validation.Detail);
        var request = Assert.Single(setup.Runner.Requests);
        Assert.Equal(setup.EntryPoint, request.FileName);
        Assert.Equal(["auth", "status"], request.Arguments);
        Assert.Equal(AccountsTestSetup.InstallDirectory, request.WorkingDirectory);
        Assert.Equal(TimeSpan.FromSeconds(10), request.Timeout);
    }

    [Fact]
    public async Task ValidateAsync_OAuth_ОкружениеПриватныйNodeПервым_КлючиУбраны()
    {
        var setup = new AccountsTestSetup();
        setup.InstallClaude();
        setup.AddOAuth();
        setup.UseApiKey();
        setup.Environment.Values[ClaudeAccountProvider.AuthTokenVariable] = "token-abcdefghijklmnopqrstuvwxyz0123456789";
        setup.Runner.OnRun = _ => Task.FromResult(new ProcessResult(0, LoggedIn, string.Empty));

        await setup.Provider.ValidateAsync(AccountsTestSetup.OAuthAccount, None);

        var environment = Assert.Single(setup.Runner.Requests).EnvironmentVariables;
        Assert.Equal(setup.NodeDirectory + @";C:\Windows\system32;C:\Windows", environment["PATH"]);
        Assert.Null(environment[ClaudeAccountProvider.ApiKeyVariable]);
        Assert.Null(environment[ClaudeAccountProvider.AuthTokenVariable]);
        Assert.Equal("1", environment[ClaudeAccountProvider.DisableAutoUpdaterVariable]);
    }

    [Fact]
    public async Task ValidateAsync_OAuth_НеЗалогинен_Протух()
    {
        var setup = new AccountsTestSetup();
        setup.InstallClaude();
        setup.Runner.OnRun = _ => Task.FromResult(new ProcessResult(1, LoggedOut, string.Empty));

        var validation = await setup.Provider.ValidateAsync(AccountsTestSetup.OAuthAccount, None);

        Assert.Equal(AccountStatus.Invalid, validation.Status);
        Assert.Equal("не залогинен", validation.Detail);
    }

    [Fact]
    public async Task ValidateAsync_OAuth_Таймаут_Неизвестно()
    {
        var setup = new AccountsTestSetup();
        setup.InstallClaude();
        setup.Runner.OnRun = _ => Task.FromResult(new ProcessResult(-1, string.Empty, string.Empty, TimedOut: true));

        var validation = await setup.Provider.ValidateAsync(AccountsTestSetup.OAuthAccount, None);

        Assert.Equal(AccountStatus.Unknown, validation.Status);
        Assert.Equal("claude auth status не завершился за 10 с.", validation.Detail);
    }

    [Fact]
    public async Task ValidateAsync_OAuth_НеКакJson_Неизвестно()
    {
        var setup = new AccountsTestSetup();
        setup.InstallClaude();
        setup.Runner.FailWith(9009, "'node' is not recognized as a command");

        var validation = await setup.Provider.ValidateAsync(AccountsTestSetup.OAuthAccount, None);

        Assert.Equal(AccountStatus.Unknown, validation.Status);
        Assert.StartsWith("claude auth status ответил не JSON:", validation.Detail);
        Assert.Contains("'node' is not recognized", validation.Detail);
    }

    [Fact]
    public async Task ValidateAsync_ЧужойХарнес_Ошибка()
    {
        var setup = new AccountsTestSetup();
        var foreign = AccountsTestSetup.OAuthAccount with { Harness = "codex" };

        await Assert.ThrowsAsync<ArgumentException>(() => setup.Provider.ValidateAsync(foreign, None));
    }
}
