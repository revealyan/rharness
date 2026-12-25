using System.Net;
using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Tests.Accounts;
using WireStatus = Rharness.Protocol.AccountStatus;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>R0.8a через роутер: accounts/validate для именованных аккаунтов (HTTP-заглушка) и native под именем.</summary>
public class StoredAccountsValidateTests
{
    private const string CreateZai = """{"name":"Мой Z.ai","harness":"claude","kind":"apiKey","provider":"zai","apiKey":"sk-zai-secret-0001-abcdefghijklmnop"}""";

    private const string ZaiModels = """{"data":[{"id":"glm-4.5-air","display_name":"GLM-4.5-Air"},{"id":"glm-4.6","display_name":"GLM-4.6"}],"has_more":false}""";

    private static async Task<(ResourcesTestSetup Setup, MethodRouter Router, string Id)> CreatedAsync(CapturingHttpHandler http)
    {
        var setup = new ResourcesTestSetup(keysHttp: http);
        var router = await setup.InitializedRouterAsync();
        var id = (await router.CallAsync(2, Methods.AccountsCreate, CreateZai))!.Result(ProtocolJson.Wire.AccountResult).Account.Id;
        return (setup, router, id);
    }

    [Theory]
    [InlineData(200, WireStatus.Valid, "HTTP 200", null)]
    [InlineData(401, WireStatus.Invalid, "Ключ отклонён (HTTP 401).", "Ключ отклонён (HTTP 401).")]
    [InlineData(500, WireStatus.Error, "Сервер ответил HTTP 500.", "Сервер ответил HTTP 500.")]
    public async Task Validate_Именованный_СтатусВРезультатеИМетаданных(int httpStatus, WireStatus status, string detail, string? lastError)
    {
        var http = CapturingHttpHandler.Json((HttpStatusCode)httpStatus, "{}");
        var (setup, router, id) = await CreatedAsync(http);

        var result = (await router.CallAsync(3, Methods.AccountsValidate, $$"""{"accountId":"{{id}}"}"""))!.Result(ProtocolJson.Wire.AccountsValidateResult);

        Assert.Equal((status, detail), (result.Status, result.Detail));
        var request = Assert.Single(http.Requests);
        Assert.Equal("https://api.z.ai/api/anthropic/v1/models?limit=1", request.Uri);
        Assert.Equal("Bearer sk-zai-secret-0001-abcdefghijklmnop", request.Headers["Authorization"]);
        var listed = (await router.CallAsync(4, Methods.AccountsList))!.Result(ProtocolJson.Wire.AccountsResult).Accounts.Single(a => a.Id == id);
        Assert.Equal(status, listed.Status);
        Assert.Equal(lastError, listed.LastError);
        Assert.NotNull(listed.LastValidatedAt);
        Assert.Null(setup.Provider.OnValidate); // native-провайдер не участвовал
    }

    [Fact]
    public async Task Validate_КлючПропал_Invalid_БезЗапроса()
    {
        var http = CapturingHttpHandler.Json(HttpStatusCode.OK, "{}");
        var (setup, router, id) = await CreatedAsync(http);
        setup.Keys.Secrets.Delete(id);

        var result = (await router.CallAsync(3, Methods.AccountsValidate, $$"""{"accountId":"{{id}}"}"""))!.Result(ProtocolJson.Wire.AccountsValidateResult);

        Assert.Equal((WireStatus.Invalid, "Ключ не найден — создайте аккаунт заново."), (result.Status, result.Detail));
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task Validate_ИменованныйNative_ХарнесНеУстановлен_HarnessNotInstalled()
    {
        var setup = new ResourcesTestSetup();
        var router = await setup.InitializedRouterAsync();
        var id = (await router.CallAsync(2, Methods.AccountsCreate, """{"name":"Родной","harness":"claude","kind":"native"}"""))!.Result(ProtocolJson.Wire.AccountResult).Account.Id;

        var response = await router.CallAsync(3, Methods.AccountsValidate, $$"""{"accountId":"{{id}}"}""");

        Assert.Equal((int)RpcErrorCode.HarnessNotInstalled, response!.Error!.Code);
    }
}
