using Rharness.Supervisor.Accounts;

namespace Rharness.Supervisor.Tests.Accounts;

/// <summary>Detect: ничего / OAuth из ~/.claude / ключ из env / оба. Секрет в записях — только маской.</summary>
public class ClaudeAccountProviderDetectTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task DetectAsync_НичегоНет_Пусто()
    {
        var setup = new AccountsTestSetup();

        var accounts = await setup.Provider.DetectAsync(None);

        Assert.Empty(accounts);
        Assert.Equal("claude", setup.Provider.Harness);
    }

    [Fact]
    public async Task DetectAsync_OAuth_ИзРодногоКонфига()
    {
        var setup = new AccountsTestSetup();
        setup.AddOAuth();

        var account = Assert.Single(await setup.Provider.DetectAsync(None));

        Assert.Equal("claude:oauth", account.Id);
        Assert.Equal("claude", account.Harness);
        Assert.Equal("tester@example.com", account.Name);
        Assert.Equal(AccountKind.Native, account.Kind); // native — подтип OAuth различает Source
        Assert.Equal(AccountSource.Config, account.Source);
        Assert.Equal(AccountStatus.Unknown, account.Status);
        Assert.Equal(setup.CredentialsPath, account.Detail);
        Assert.Null(account.SecretMask);
        Assert.DoesNotContain(AccountsTestSetup.OAuthToken, account.ToString());
    }

    [Fact]
    public async Task DetectAsync_OAuthБезЗаписиОАккаунте_ИмяПоУмолчанию()
    {
        var setup = new AccountsTestSetup();
        setup.AddOAuth(email: null);

        var account = Assert.Single(await setup.Provider.DetectAsync(None));

        Assert.Equal(ClaudeAccountProvider.OAuthAccountName, account.Name);
    }

    [Fact]
    public async Task DetectAsync_КлючИзОкружения_МаскаБезСекрета()
    {
        var setup = new AccountsTestSetup();
        setup.UseApiKey();

        var account = Assert.Single(await setup.Provider.DetectAsync(None));

        Assert.Equal("claude:apiKey", account.Id);
        Assert.Equal("Claude Code (ANTHROPIC_API_KEY)", account.Name);
        Assert.Equal(AccountKind.Native, account.Kind); // native — подтип «ключ» различает Source
        Assert.Equal(AccountSource.Env, account.Source);
        Assert.Equal(AccountStatus.Unknown, account.Status);
        Assert.Equal("переменная окружения ANTHROPIC_API_KEY", account.Detail);
        Assert.Equal("sk-…MNOP", account.SecretMask);
        Assert.DoesNotContain(AccountsTestSetup.ApiKey, account.ToString());
    }

    [Fact]
    public async Task DetectAsync_TokenШлюза_ТожеКлюч()
    {
        var setup = new AccountsTestSetup();
        setup.Environment.Values[ClaudeAccountProvider.AuthTokenVariable] = AccountsTestSetup.ApiKey;

        var account = Assert.Single(await setup.Provider.DetectAsync(None));

        Assert.Equal("claude:apiKey", account.Id);
        Assert.Equal("переменная окружения ANTHROPIC_AUTH_TOKEN", account.Detail);
    }

    [Fact]
    public async Task DetectAsync_Оба_ДваАккаунта()
    {
        var setup = new AccountsTestSetup();
        setup.AddOAuth();
        setup.UseApiKey();

        var accounts = await setup.Provider.DetectAsync(None);

        Assert.Equal(["claude:oauth", "claude:apiKey"], accounts.Select(a => a.Id));
    }

    [Fact]
    public async Task DetectAsync_ТолькоMcpOAuth_НеАккаунт()
    {
        var setup = new AccountsTestSetup();
        setup.FileSystem.WriteAllText(setup.CredentialsPath, "{\"mcpOAuth\":{\"plugin:x|1\":{\"access\":\"mcp-secret\"}}}");

        Assert.Empty(await setup.Provider.DetectAsync(None));
    }

    [Fact]
    public async Task DetectAsync_БитыйJson_КакНичего()
    {
        var setup = new AccountsTestSetup();
        setup.FileSystem.WriteAllText(setup.CredentialsPath, "{не json");

        Assert.Empty(await setup.Provider.DetectAsync(None));
    }

    [Fact]
    public async Task DetectAsync_ClaudeConfigDir_ФайлыВНём()
    {
        var setup = new AccountsTestSetup();
        setup.Environment.Values[ClaudeConfigPaths.ConfigDirectoryVariable] = @"D:\claude-cfg";
        setup.FileSystem.WriteAllText(@"D:\claude-cfg\.credentials.json", "{\"claudeAiOauth\":{\"accessToken\":\"" + AccountsTestSetup.OAuthToken + "\"}}");
        setup.FileSystem.WriteAllText(@"D:\claude-cfg\.claude.json", "{\"oauthAccount\":{\"emailAddress\":\"other@example.com\"}}");

        var account = Assert.Single(await setup.Provider.DetectAsync(None));

        Assert.Equal("other@example.com", account.Name);
        Assert.Equal(@"D:\claude-cfg\.credentials.json", account.Detail);
    }
}
