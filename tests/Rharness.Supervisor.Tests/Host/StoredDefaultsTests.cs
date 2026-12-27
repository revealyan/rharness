using Rharness.Protocol;
using Rharness.Supervisor.Tests.Accounts;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>R0.8a через роутер: defaults/get | set — база харнеса; аккаунт должен быть известен; удаление аккаунта сбрасывает базу.</summary>
public class StoredDefaultsTests
{
    private const string CreateZai = """{"name":"Мой Z.ai","harness":"claude","kind":"apiKey","provider":"zai","apiKey":"sk-zai-secret-0001-abcdefghijklmnop"}""";

    [Fact]
    public async Task Get_Пусто_Нули_HarnessUnknown()
    {
        var router = await new ResourcesTestSetup().InitializedRouterAsync();

        Assert.Equal(new HarnessDefault("claude", null, null), (await router.CallAsync(2, Methods.DefaultsGet, """{"harness":"claude"}"""))!.Result(ProtocolJson.Wire.HarnessDefault));
        var unknown = await router.CallAsync(3, Methods.DefaultsGet, """{"harness":"gemini"}""");
        Assert.Equal((int)RpcErrorCode.HarnessUnknown, unknown!.Error!.Code);
        var missing = await router.CallAsync(4, Methods.DefaultsGet);
        Assert.Equal((int)RpcErrorCode.InvalidParams, missing!.Error!.Code);
    }

    [Fact]
    public async Task Set_ИменованныйАккаунт_GetВозвращаетФайлПереживает()
    {
        var setup = new ResourcesTestSetup();
        var router = await setup.InitializedRouterAsync();
        var id = (await router.CallAsync(2, Methods.AccountsCreate, CreateZai))!.Result(ProtocolJson.Wire.AccountResult).Account.Id;

        var set = (await router.CallAsync(3, Methods.DefaultsSet, $$"""{"harness":"claude","accountId":"{{id}}","model":"glm-4.6"}"""))!.Result(ProtocolJson.Wire.HarnessDefault);

        Assert.Equal(new HarnessDefault("claude", id, "glm-4.6"), set);
        Assert.Equal(set, (await router.CallAsync(4, Methods.DefaultsGet, """{"harness":"claude"}"""))!.Result(ProtocolJson.Wire.HarnessDefault));
        Assert.Contains(id, setup.Keys.FileSystem.ReadAllText(setup.Keys.Paths.DefaultsFile));
    }

    [Fact]
    public async Task Set_НезнакомыйАккаунт_AccountNotFound_NativeИзКэшаМожно()
    {
        var setup = new ResourcesTestSetup();
        setup.Provider.Accounts.Add(ResourcesTestSetup.OAuthAccount);
        var router = await setup.InitializedRouterAsync();

        var unknown = await router.CallAsync(2, Methods.DefaultsSet, """{"harness":"claude","accountId":"acc_nope"}""");
        Assert.Equal((int)RpcErrorCode.AccountNotFound, unknown!.Error!.Code);
        Assert.Null(setup.Keys.Defaults.Get("claude"));

        var native = (await router.CallAsync(3, Methods.DefaultsSet, """{"harness":"claude","accountId":"claude:oauth"}"""))!.Result(ProtocolJson.Wire.HarnessDefault);
        Assert.Equal("claude:oauth", native.AccountId); // native ещё не в кэше — set сам сделал detect

        var cleared = (await router.CallAsync(4, Methods.DefaultsSet, """{"harness":"claude","accountId":"claude:oauth"}"""))!.Result(ProtocolJson.Wire.HarnessDefault);
        Assert.Null(cleared.Model); // model не задан — сброшена
        Assert.Equal("claude:oauth", setup.Keys.Defaults.Get("claude")!.AccountId);

        var gone = (await router.CallAsync(5, Methods.DefaultsSet, """{"harness":"claude"}"""))!.Result(ProtocolJson.Wire.HarnessDefault);
        Assert.Equal(new HarnessDefault("claude", null, null), gone);
        Assert.Null(setup.Keys.Defaults.Get("claude"));
    }

    [Fact]
    public async Task УдалениеАккаунта_СбрасываетБазу()
    {
        var setup = new ResourcesTestSetup();
        var router = await setup.InitializedRouterAsync();
        var id = (await router.CallAsync(2, Methods.AccountsCreate, CreateZai))!.Result(ProtocolJson.Wire.AccountResult).Account.Id;
        await router.CallAsync(3, Methods.DefaultsSet, $$"""{"harness":"claude","accountId":"{{id}}","model":"glm-4.6"}""");

        await router.CallAsync(4, Methods.AccountsDelete, $$"""{"accountId":"{{id}}"}""");

        Assert.Equal(new HarnessDefault("claude", null, null), (await router.CallAsync(5, Methods.DefaultsGet, """{"harness":"claude"}"""))!.Result(ProtocolJson.Wire.HarnessDefault));
    }
}
