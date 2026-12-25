using System.Runtime.Versioning;
using Rharness.Supervisor.Accounts;

namespace Rharness.Supervisor.Tests.Accounts;

/// <summary>Материализация apiKey-аккаунтов трёх провайдеров и native: env спеки запуска, каталог конфига создан, ключа нет в сообщениях исключений.</summary>
public class AccountMaterializerTests
{
    [Fact]
    public void Anthropic_КлючВApiKey_БезBaseUrl_КаталогКонфигаСвой()
    {
        var setup = new KeyAccountsTestSetup();
        var record = setup.AddKey(AccountProvider.Anthropic);

        var env = setup.Materializer.Materialize(record);

        Assert.Equal(KeyAccountsTestSetup.Secret, env["ANTHROPIC_API_KEY"]);
        Assert.Null(env["ANTHROPIC_AUTH_TOKEN"]); // унаследованный токен не просочится
        Assert.Null(env["ANTHROPIC_BASE_URL"]); // стандартный anthropic — переменная снимается
        Assert.Equal(setup.Paths.ConfigDirectory(record.Id), env["CLAUDE_CONFIG_DIR"]);
        Assert.True(setup.FileSystem.DirectoryExists(setup.Paths.ConfigDirectory(record.Id)));
    }

    [Fact]
    public void Zai_КлючВAuthToken_СтандартныйBaseUrl()
    {
        var setup = new KeyAccountsTestSetup();
        var env = setup.Materializer.Materialize(setup.AddKey(AccountProvider.Zai));

        Assert.Equal(KeyAccountsTestSetup.Secret, env["ANTHROPIC_AUTH_TOKEN"]);
        Assert.Null(env["ANTHROPIC_API_KEY"]);
        Assert.Equal("https://api.z.ai/api/anthropic", env["ANTHROPIC_BASE_URL"]);
        Assert.Contains("accounts\\acc_", env["CLAUDE_CONFIG_DIR"]!);
    }

    [Fact]
    public void OpenAi_КлючВAuthToken_СвойBaseUrlБезХвостовогоСлеша()
    {
        var setup = new KeyAccountsTestSetup();
        var env = setup.Materializer.Materialize(setup.AddKey(AccountProvider.Openai, baseUrl: "https://router.example/v1/"));

        Assert.Equal(KeyAccountsTestSetup.Secret, env["ANTHROPIC_AUTH_TOKEN"]);
        Assert.Null(env["ANTHROPIC_API_KEY"]);
        Assert.Equal("https://router.example/v1", env["ANTHROPIC_BASE_URL"]);
        Assert.True(setup.FileSystem.DirectoryExists(env["CLAUDE_CONFIG_DIR"]!));
    }

    [Fact]
    public void Anthropic_СвойBaseUrl_ПеременнаяЗадана()
    {
        var setup = new KeyAccountsTestSetup();
        var env = setup.Materializer.Materialize(setup.AddKey(AccountProvider.Anthropic, baseUrl: "https://proxy.example"));

        Assert.Equal("https://proxy.example", env["ANTHROPIC_BASE_URL"]);
        Assert.Equal(KeyAccountsTestSetup.Secret, env["ANTHROPIC_API_KEY"]);
    }

    [Fact]
    public void Native_КакСейчас_ТолькоУбратьEnvКлючи_КаталогаКонфигаНет()
    {
        var setup = new KeyAccountsTestSetup();

        var env = setup.Materializer.Materialize(setup.AddNative());

        Assert.Null(env["ANTHROPIC_API_KEY"]);
        Assert.Null(env["ANTHROPIC_AUTH_TOKEN"]);
        Assert.Null(env["ANTHROPIC_BASE_URL"]);
        Assert.False(env.ContainsKey("CLAUDE_CONFIG_DIR"));
    }

    [Fact]
    public void КлючПропал_ИсключениеБезКлюча_АккаунтНайденПоИд()
    {
        var setup = new KeyAccountsTestSetup();
        var record = setup.AddKey(AccountProvider.Zai);
        setup.Secrets.Secrets.Clear();

        var error = Assert.Throws<AccountMaterializationException>(() => setup.Materializer.Materialize(record.Id));

        Assert.Equal(record.Id, error.AccountId);
        Assert.DoesNotContain(KeyAccountsTestSetup.Secret, error.Message);
        Assert.Equal(record, setup.Materializer.Find(record.Id));
        Assert.Null(setup.Materializer.Find("acc_nope"));
        Assert.Throws<AccountMaterializationException>(() => setup.Materializer.Materialize("acc_nope"));
    }
}
