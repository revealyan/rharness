using Rharness.Supervisor.Accounts;

namespace Rharness.Supervisor.Tests.Accounts;

/// <summary>
/// R0.11a: материализация аккаунта Codex — CODEX_HOME на наш каталог с config.toml / auth.json / models.json,
/// ключ env-переменной (openai → OPENAI_API_KEY, zai → ZAI_API_KEY); native — только снять чужие переменные;
/// матрица «харнес × провайдер»: anthropic → NOT_SUPPORTED codex:anthropic.
/// </summary>
public class CodexAccountMaterializerTests
{
    [Fact]
    public void OpenAi_КлючВEnvИAuthJson_CodexHomeСConfigToml()
    {
        var setup = new KeyAccountsTestSetup();
        var record = setup.AddKey(AccountProvider.Openai, harness: "codex");

        var env = setup.Materializer.Materialize(record);

        var home = setup.Paths.CodexHomeDirectory(record.Id);
        Assert.Equal(KeyAccountsTestSetup.Secret, env["OPENAI_API_KEY"]);
        Assert.Null(env["ZAI_API_KEY"]);
        Assert.Equal(home, env["CODEX_HOME"]);
        Assert.Contains("accounts\\acc_", home);
        Assert.DoesNotContain("ANTHROPIC", env.Keys);
        var config = setup.FileSystem.ReadAllText(Path.Combine(home, CodexConfig.ConfigFileName));
        Assert.Contains("cli_auth_credentials_store = \"file\"", config);
        Assert.Contains("check_for_update_on_startup = false", config);
        Assert.Contains("approval_policy = \"on-request\"", config);
        Assert.Contains("sandbox_mode = \"workspace-write\"", config);
        Assert.DoesNotContain("model_provider", config); // встроенный openai
        var auth = setup.FileSystem.ReadAllText(Path.Combine(home, CodexConfig.AuthFileName));
        Assert.Contains("\"OPENAI_API_KEY\":\"" + KeyAccountsTestSetup.Secret + "\"", auth);
        Assert.Contains("\"last_refresh\":", auth);
        Assert.False(setup.FileSystem.FileExists(Path.Combine(home, CodexConfig.CatalogFileName)));
    }

    [Fact]
    public void Zai_КлючВZaiApiKey_ConfigСПровайдеромResponsesИКаталогМоделей()
    {
        var setup = new KeyAccountsTestSetup();
        var record = setup.AddKey(AccountProvider.Zai, harness: "codex");

        var env = setup.Materializer.Materialize(record);

        var home = setup.Paths.CodexHomeDirectory(record.Id);
        Assert.Equal(KeyAccountsTestSetup.Secret, env["ZAI_API_KEY"]);
        Assert.Null(env["OPENAI_API_KEY"]);
        Assert.Equal(home, env["CODEX_HOME"]);
        var config = setup.FileSystem.ReadAllText(Path.Combine(home, CodexConfig.ConfigFileName));
        Assert.Contains("model_provider = \"zai\"", config);
        Assert.Contains("model = \"glm-5.4\"", config); // дефолт Codex у Z.ai нет
        Assert.Contains("model_catalog_json = '" + Path.Combine(home, CodexConfig.CatalogFileName) + "'", config); // literal-строка TOML
        Assert.Contains("[model_providers.zai]", config);
        Assert.Contains("base_url = \"https://api.z.ai/api/v1\"", config); // Responses-эндпоинт, не paas/v4
        Assert.Contains("env_key = \"ZAI_API_KEY\"", config);
        Assert.Contains("wire_api = \"responses\"", config);
        Assert.Contains("\"slug\":\"glm-5.4\"", setup.FileSystem.ReadAllText(Path.Combine(home, CodexConfig.CatalogFileName)));
        Assert.False(setup.FileSystem.FileExists(Path.Combine(home, CodexConfig.AuthFileName))); // ключ не дублируется в файл
    }

    [Fact]
    public void Zai_СвойBaseUrl_ПодменяетResponsesЭндпоинт()
    {
        var setup = new KeyAccountsTestSetup();
        var record = setup.AddKey(AccountProvider.Zai, baseUrl: "https://glm.example/v1/", harness: "codex");

        setup.Materializer.Materialize(record);

        Assert.Contains("base_url = \"https://glm.example/v1\"", setup.FileSystem.ReadAllText(Path.Combine(setup.Paths.CodexHomeDirectory(record.Id), CodexConfig.ConfigFileName)));
    }

    [Fact]
    public void Native_ТолькоСнятьЧужиеПеременные_КаталогаНет()
    {
        var setup = new KeyAccountsTestSetup();
        var record = setup.Store.Add(new AccountRecord(setup.Store.NewId(), "Родной", "codex", AccountKind.Native, DateTime.UtcNow));

        var env = setup.Materializer.Materialize(record);

        Assert.Equal([null, null, null], [env["OPENAI_API_KEY"], env["ZAI_API_KEY"], env["CODEX_HOME"]]);
        Assert.Equal(3, env.Count);
        Assert.False(setup.FileSystem.DirectoryExists(setup.Paths.CodexHomeDirectory(record.Id)));
    }

    [Fact]
    public void Anthropic_МатериализацияОтказ_БезКлючаВСообщение()
    {
        var setup = new KeyAccountsTestSetup();
        var record = setup.AddKey(AccountProvider.Anthropic, harness: "codex");

        var error = Assert.Throws<AccountMaterializationException>(() => setup.Materializer.Materialize(record));

        Assert.Equal(record.Id, error.AccountId);
        Assert.Contains("Anthropic", error.Message);
        Assert.DoesNotContain(KeyAccountsTestSetup.Secret, error.Message);
        Assert.False(setup.FileSystem.DirectoryExists(setup.Paths.CodexHomeDirectory(record.Id)));
    }

    [Fact]
    public void Матрица_Значения()
    {
        Assert.True(HarnessProviders.IsSupported("claude", AccountProvider.Anthropic));
        Assert.True(HarnessProviders.IsSupported("codex", AccountProvider.Openai));
        Assert.False(HarnessProviders.IsSupported("codex", AccountProvider.Anthropic));
        Assert.Equal("codex:anthropic", HarnessProviders.Feature("Codex", AccountProvider.Anthropic));
        Assert.Throws<UnsupportedHarnessProviderException>(() => ProviderEndpoints.ForHarness("codex", AccountProvider.Anthropic, ""));
        var zai = ProviderEndpoints.ForHarness("codex", AccountProvider.Zai, "");
        Assert.Equal(("https://api.z.ai/api/anthropic", true), (zai.BaseUrl, zai.Bearer)); // id моделей одинаковы для обоих протоколов Z.ai
    }

    [Fact]
    public void Материализация_ПоХарнесуСессии_НеПоПолюАккаунта()
    {
        var setup = new KeyAccountsTestSetup();
        var record = setup.AddKey(AccountProvider.Openai, harness: "claude"); // аккаунт создавали для Claude…

        var env = setup.Materializer.Materialize(record, "codex"); // …а сессия — Codex: один аккаунт кормит несколько харнесов

        Assert.Equal(KeyAccountsTestSetup.Secret, env["OPENAI_API_KEY"]);
        Assert.False(env.ContainsKey("ANTHROPIC_AUTH_TOKEN")); // переменных Claude в спеке Codex нет
        Assert.Equal(setup.Paths.CodexHomeDirectory(record.Id), env["CODEX_HOME"]);
    }
}
