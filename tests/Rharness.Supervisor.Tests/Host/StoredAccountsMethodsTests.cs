using System.Net;
using System.Text.Json.Nodes;
using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Tests.Accounts;
using WireStatus = Rharness.Protocol.AccountStatus;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// R0.8a через роутер: accounts/create | update | delete — метаданные без секрета, ключ в секретах, list сливает native
/// и именованные; ошибки параметров. Проверка, модели и база — StoredAccountsModelsTests / StoredDefaultsTests.
/// </summary>
public class StoredAccountsMethodsTests
{
    private const string Key = "sk-zai-secret-0001-abcdefghijklmnop";

    private const string CreateZai =
        """{"name":"Мой Z.ai","harness":"claude","kind":"apiKey","provider":"zai","apiKey":"sk-zai-secret-0001-abcdefghijklmnop","baseUrl":"https://api.z.ai/api/anthropic"}""";

    [Fact]
    public async Task Create_АккаунтБезКлючаВОтвете_КлючВСекретах_ListПоказывает()
    {
        var setup = new ResourcesTestSetup();
        setup.Provider.Accounts.Add(ResourcesTestSetup.OAuthAccount);
        var router = await setup.InitializedRouterAsync();

        var created = (await router.CallAsync(2, Methods.AccountsCreate, CreateZai))!;
        Assert.Null(created.Error);
        var raw = created.Result!.Value.GetRawText();
        Assert.DoesNotContain(Key, raw);
        var account = created.Result(ProtocolJson.Wire.AccountResult).Account;
        Assert.StartsWith("acc_", account.Id);
        Assert.Equal(("claude", "Мой Z.ai", Protocol.AccountKind.ApiKey, Protocol.AccountProvider.Zai, "https://api.z.ai/api/anthropic"), (account.Harness, account.Name, account.Kind, account.Provider, account.BaseUrl));
        Assert.True(account.HasKey);
        Assert.Equal(WireStatus.Unknown, account.Status);
        Assert.InRange(account.CreatedAt!.Value, DateTime.UtcNow.AddSeconds(-1), DateTime.UtcNow.AddSeconds(1));
        Assert.Null(account.Source);
        Assert.Equal(Key, setup.Keys.Secrets.Secrets[account.Id]);
        Assert.DoesNotContain(Key, setup.Keys.AccountsJson);

        var listed = (await router.CallAsync(3, Methods.AccountsList))!.Result(ProtocolJson.Wire.AccountsResult).Accounts;
        Assert.Equal(["claude:oauth", account.Id], listed.Select(a => a.Id).ToArray()); // native из кэша + именованный из магазина
        Assert.DoesNotContain(Key, (await router.CallAsync(4, Methods.AccountsList))!.Result!.Value.GetRawText());
    }

    [Fact]
    public async Task Create_Native_РоднойКонфигПодИменем()
    {
        var router = await new ResourcesTestSetup().InitializedRouterAsync();

        var account = (await router.CallAsync(2, Methods.AccountsCreate, """{"name":"Родной Claude","harness":"claude","kind":"native"}"""))!
            .Result(ProtocolJson.Wire.AccountResult).Account;

        Assert.Equal((Protocol.AccountKind.Native, Protocol.AccountSource.Config), (account.Kind, account.Source));
        Assert.Null(account.Provider);
        Assert.Null(account.HasKey);
        Assert.Equal("Родной Claude", account.Name);
    }

    [Theory]
    [InlineData("""{"harness":"claude","kind":"apiKey","provider":"zai","apiKey":"k"}""", "name")]
    [InlineData("""{"name":"x","harness":"claude","kind":"apiKey","apiKey":"k"}""", "provider")]
    [InlineData("""{"name":"x","harness":"claude","kind":"apiKey","provider":"zai"}""", "apiKey")]
    [InlineData("""{"name":"x","harness":"claude","kind":"apiKey","provider":"zai","apiKey":"k","baseUrl":"notaurl"}""", "baseUrl")]
    public async Task Create_НеверныеПараметры_InvalidParams(string parms, string field)
    {
        var setup = new ResourcesTestSetup();
        var router = await setup.InitializedRouterAsync();

        var response = await router.CallAsync(2, Methods.AccountsCreate, parms);

        Assert.Equal((int)RpcErrorCode.InvalidParams, response!.Error!.Code);
        var data = JsonNode.Parse(response.Error.Data!.Value.GetRawText())!;
        Assert.Equal(field, data["field"]!.GetValue<string>());
        Assert.Empty(setup.Keys.Store.List());
        Assert.Empty(setup.Keys.Secrets.Secrets);
    }

    [Fact]
    public async Task Create_НезнакомыйХарнес_HarnessUnknown_ИменованныхНеСтало()
    {
        var setup = new ResourcesTestSetup();
        var router = await setup.InitializedRouterAsync();

        var response = await router.CallAsync(2, Methods.AccountsCreate, """{"name":"x","harness":"gemini","kind":"apiKey","provider":"openai","apiKey":"k"}""");

        Assert.Equal((int)RpcErrorCode.HarnessUnknown, response!.Error!.Code);
        Assert.Empty(setup.Keys.Store.List());
    }

    [Fact]
    public async Task Update_ИмяBaseUrlКлюч_СбросBaseUrlПустойСтрокой_КэшМоделейЗабыт()
    {
        var setup = new ResourcesTestSetup();
        var router = await setup.InitializedRouterAsync();
        var id = (await router.CallAsync(2, Methods.AccountsCreate, CreateZai))!.Result(ProtocolJson.Wire.AccountResult).Account.Id;
        setup.Keys.Providers.Remember(id, [new ProviderModel("glm-4.6", null)], DateTimeOffset.UtcNow);

        var renamed = (await router.CallAsync(3, Methods.AccountsUpdate, $$"""{"accountId":"{{id}}","name":"Рабочий"}"""))!.Result(ProtocolJson.Wire.AccountResult).Account;
        Assert.Equal(("Рабочий", "https://api.z.ai/api/anthropic"), (renamed.Name, renamed.BaseUrl));
        Assert.True(setup.Keys.Providers.TryGetCached(id, out _, out _)); // только имя — модели не устарели

        var reset = (await router.CallAsync(4, Methods.AccountsUpdate, $$"""{"accountId":"{{id}}","baseUrl":""}"""))!.Result(ProtocolJson.Wire.AccountResult).Account;
        Assert.Equal("Рабочий", reset.Name);
        Assert.Null(reset.BaseUrl); // стандартный для провайдера
        Assert.False(setup.Keys.Providers.TryGetCached(id, out _, out _)); // сменился адрес — список устарел

        Assert.Null((await router.CallAsync(5, Methods.AccountsUpdate, $$"""{"accountId":"{{id}}","apiKey":"sk-new-key-000000000000"}"""))!.Error);
        Assert.Equal("sk-new-key-000000000000", setup.Keys.Secrets.Secrets[id]);
        Assert.DoesNotContain("sk-new-key", (await router.CallAsync(6, Methods.AccountsList))!.Result!.Value.GetRawText());

        var missing = await router.CallAsync(7, Methods.AccountsUpdate, """{"accountId":"acc_nope","name":"x"}""");
        Assert.Equal((int)RpcErrorCode.AccountNotFound, missing!.Error!.Code);
    }

    [Fact]
    public async Task Delete_МетаданныеСекретКэшКаталогБаза_ПовторноAccountNotFound()
    {
        var setup = new ResourcesTestSetup();
        var router = await setup.InitializedRouterAsync();
        var id = (await router.CallAsync(2, Methods.AccountsCreate, CreateZai))!.Result(ProtocolJson.Wire.AccountResult).Account.Id;
        setup.Keys.Providers.Remember(id, [new ProviderModel("glm-4.6", null)], DateTimeOffset.UtcNow);
        setup.Keys.Defaults.Set("claude", id, "glm-4.6");
        setup.Keys.FileSystem.CreateDirectory(setup.Keys.Paths.ConfigDirectory(id));

        var deleted = await router.CallAsync(3, Methods.AccountsDelete, $$"""{"accountId":"{{id}}"}""");

        Assert.Null(deleted!.Error);
        Assert.Empty(setup.Keys.Store.List());
        Assert.Equal([id], setup.Keys.Secrets.Deleted);
        Assert.False(setup.Keys.Providers.TryGetCached(id, out _, out _));
        Assert.Null(setup.Keys.Defaults.Get("claude"));
        Assert.False(setup.Keys.FileSystem.DirectoryExists(setup.Keys.Paths.ConfigDirectory(id)));
        Assert.Equal((int)RpcErrorCode.AccountNotFound, (await router.CallAsync(4, Methods.AccountsDelete, $$"""{"accountId":"{{id}}"}"""))!.Error!.Code);
        Assert.Equal((int)RpcErrorCode.AccountNotFound, (await router.CallAsync(5, Methods.AccountsValidate, """{"accountId":"claude:oauth"}"""))!.Error!.Code); // native — не в магазине, и в кэше нет
    }
}
