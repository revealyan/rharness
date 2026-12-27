using System.Net;
using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Tests.Accounts;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>R0.11a: <c>accounts/create {harness:"codex"}</c> и <c>accounts/models</c> для Codex — OpenAI-совместимый список тем же ProviderClient; codex + anthropic → NOT_SUPPORTED.</summary>
public class CodexAccountsTests
{
    private const string CreateOpenAi = """{"name":"Ключ OpenAI","harness":"codex","kind":"apiKey","provider":"openai","apiKey":"sk-openai-secret-0001-abcdefghijklmnop"}""";

    private const string CreateZai = """{"name":"Z.ai для Codex","harness":"codex","kind":"apiKey","provider":"zai","apiKey":"sk-zai-secret-0001-abcdefghijklmnop"}""";

    private const string CreateAnthropic = """{"name":"Anthropic","harness":"codex","kind":"apiKey","provider":"anthropic","apiKey":"sk-ant-secret-0001-abcdefghijklmnop"}""";

    private const string Models = """{"data":[{"id":"gpt-5.4","display_name":null},{"id":"gpt-5.4-mini","display_name":null}],"has_more":false}""";

    [Fact]
    public async Task МоделиOpenAi_ТотЖеПровайдерКлиент_BearerСписокМоделей()
    {
        var http = CapturingHttpHandler.Json(HttpStatusCode.OK, Models);
        var setup = new ResourcesTestSetup(keysHttp: http);
        var router = await setup.InitializedRouterAsync();
        var raw = await router.CallAsync(2, Methods.AccountsCreate, CreateOpenAi);
        Assert.True(raw!.Error is null, raw.Error?.Code + " " + raw.Error?.Message + " " + raw.Error?.Data?.GetRawText());
        var created = raw.Result(ProtocolJson.Wire.AccountResult).Account;
        Assert.Equal(("codex", AccountProvider.Openai), (created.Harness, created.Provider));

        var result = (await router.CallAsync(3, Methods.AccountsModels, $$"""{"accountId":"{{created.Id}}"}"""))!.Result(ProtocolJson.Wire.AccountsModelsResult);

        Assert.Equal(["gpt-5.4", "gpt-5.4-mini"], result.Models.Select(m => m.Id).ToArray());
        var request = Assert.Single(http.Requests);
        Assert.Equal("GET https://api.openai.com/v1/models?limit=1000", request.Method + " " + request.Uri);
        Assert.Equal("Bearer sk-openai-secret-0001-abcdefghijklmnop", request.Headers["Authorization"]);
        Assert.False(request.Headers.ContainsKey("x-api-key"));
        Assert.False(request.Headers.ContainsKey("anthropic-version"));
        Assert.Equal(AccountStatus.Valid, (AccountStatus)setup.Keys.Store.Find(created.Id)!.Status);
    }

    [Fact]
    public async Task МоделиZai_AnthropicАдресZai_ТотЖеСписокМоделей()
    {
        var http = CapturingHttpHandler.Json(HttpStatusCode.OK, Models);
        var setup = new ResourcesTestSetup(keysHttp: http);
        var router = await setup.InitializedRouterAsync();
        var id = (await router.CallAsync(2, Methods.AccountsCreate, CreateZai))!.Result(ProtocolJson.Wire.AccountResult).Account.Id;

        var result = (await router.CallAsync(3, Methods.AccountsModels, $$"""{"accountId":"{{id}}"}"""))!.Result(ProtocolJson.Wire.AccountsModelsResult);

        Assert.Equal(2, result.Models.Length);
        var request = Assert.Single(http.Requests);
        Assert.Equal("https://api.z.ai/api/anthropic/v1/models?limit=1000", request.Uri);
        Assert.Equal("Bearer sk-zai-secret-0001-abcdefghijklmnop", request.Headers["Authorization"]);
    }

    [Fact]
    public async Task CodexAnthropic_СоздатьМожно_МоделиNotSupported()
    {
        var http = CapturingHttpHandler.Json(HttpStatusCode.OK, Models);
        var setup = new ResourcesTestSetup(keysHttp: http);
        var router = await setup.InitializedRouterAsync();
        var id = (await router.CallAsync(2, Methods.AccountsCreate, CreateAnthropic))!.Result(ProtocolJson.Wire.AccountResult).Account.Id; // аккаунт есть

        var response = await router.CallAsync(3, Methods.AccountsModels, $$"""{"accountId":"{{id}}"}""");

        Assert.Equal((int)RpcErrorCode.NotSupported, response!.Error!.Code);
        Assert.Equal("""{"feature":"codex:anthropic"}""", response.Error.Data!.Value.GetRawText());
        Assert.Empty(http.Requests); // в сеть не ходили
    }
}
