using System.Net;
using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Tests.Accounts;
using WireStatus = Rharness.Protocol.AccountStatus;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>R0.8a через роутер: accounts/validate и accounts/models для именованных аккаунтов (HTTP-заглушка), native-ключ из env, OAuth — NOT_SUPPORTED.</summary>
public class StoredAccountsModelsTests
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

    [Fact]
    public async Task Модели_ПервыйЗапросКПровайдеру_ПотомКэш_RefreshМимоКэша_СтатусValid()
    {
        var http = CapturingHttpHandler.Json(HttpStatusCode.OK, ZaiModels);
        var (setup, router, id) = await CreatedAsync(http);

        var first = (await router.CallAsync(3, Methods.AccountsModels, $$"""{"accountId":"{{id}}"}"""))!.Result(ProtocolJson.Wire.AccountsModelsResult);
        var second = (await router.CallAsync(4, Methods.AccountsModels, $$"""{"accountId":"{{id}}"}"""))!.Result(ProtocolJson.Wire.AccountsModelsResult);
        var refreshed = (await router.CallAsync(5, Methods.AccountsModels, $$"""{"accountId":"{{id}}","refresh":true}"""))!.Result(ProtocolJson.Wire.AccountsModelsResult);

        Assert.Equal(["glm-4.5-air", "glm-4.6"], first.Models.Select(m => m.Id).ToArray());
        Assert.Equal("GLM-4.6", first.Models[1].DisplayName);
        Assert.False(first.FromCache);
        Assert.True(second.FromCache);
        Assert.Equal(first.FetchedAt, second.FetchedAt);
        Assert.False(refreshed.FromCache);
        Assert.Equal(2, http.Requests.Count);
        Assert.All(http.Requests, request => Assert.EndsWith("/v1/models?limit=1000", request.Uri));
        Assert.Equal(WireStatus.Valid, (WireStatus)setup.Keys.Store.Find(id)!.Status); // успешный список = ключ рабочий
    }

    [Fact]
    public async Task Модели_401_AccountInvalid_ИСтатусInvalid_Сеть_InternalError()
    {
        var http = CapturingHttpHandler.Json(HttpStatusCode.Unauthorized, """{"error":"bad key"}""");
        var (setup, router, id) = await CreatedAsync(http);

        var rejected = await router.CallAsync(3, Methods.AccountsModels, $$"""{"accountId":"{{id}}"}""");

        Assert.Equal((int)RpcErrorCode.AccountInvalid, rejected!.Error!.Code);
        Assert.Contains("\"accountId\":\"" + id, rejected.Error.Data!.Value.GetRawText());
        Assert.Equal(WireStatus.Invalid, (WireStatus)setup.Keys.Store.Find(id)!.Status);
        Assert.Equal("Сервер ответил HTTP 401. {\"error\":\"bad key\"}", setup.Keys.Store.Find(id)!.LastError);

        var down = new ResourcesTestSetup(keysHttp: new CapturingHttpHandler(_ => Task.FromException<HttpResponseMessage>(new HttpRequestException("offline"))));
        var router2 = await down.InitializedRouterAsync();
        var id2 = (await router2.CallAsync(2, Methods.AccountsCreate, CreateZai))!.Result(ProtocolJson.Wire.AccountResult).Account.Id;
        var error = await router2.CallAsync(3, Methods.AccountsModels, $$"""{"accountId":"{{id2}}"}""");
        Assert.Equal((int)RpcErrorCode.InternalServerError, error!.Error!.Code);
        Assert.Contains("offline", error.Error.Data!.Value.GetRawText());
        Assert.Equal(WireStatus.Error, (WireStatus)down.Keys.Store.Find(id2)!.Status);
    }

    [Fact]
    public async Task Модели_NativeOauth_NotSupported_NativeКлючИзEnv_СпрашиваетПровайдераСАдресомОкружения()
    {
        var setup = new ResourcesTestSetup();
        setup.Provider.Accounts.Add(ResourcesTestSetup.ApiKeyAccount);
        setup.Provider.Accounts.Add(ResourcesTestSetup.OAuthAccount);
        var router = await setup.InitializedRouterAsync();
        await router.CallAsync(2, Methods.AccountsList); // native-аккаунты — в кэш

        var oauth = await router.CallAsync(3, Methods.AccountsModels, """{"accountId":"claude:oauth"}""");
        Assert.Equal((int)RpcErrorCode.NotSupported, oauth!.Error!.Code);

        setup.Keys.Environment.Values["ANTHROPIC_BASE_URL"] = "https://gw.example";
        setup.Keys.Environment.Values["ANTHROPIC_AUTH_TOKEN"] = "sk-gw-token-000000";
        var listed = (await router.CallAsync(4, Methods.AccountsModels, """{"accountId":"claude:apiKey"}"""))!.Result(ProtocolJson.Wire.AccountsModelsResult);

        Assert.Equal("claude:apiKey", listed.AccountId);
        Assert.Empty(listed.Models); // заглушка ResourcesTestSetup отвечает {"data":[]}
        var request = setup.Keys.Http.Requests[^1];
        Assert.Equal("https://gw.example/v1/models?limit=1000", request.Uri);
        Assert.Equal("Bearer sk-gw-token-000000", request.Headers["Authorization"]);
        Assert.Equal("2023-06-01", request.Headers["anthropic-version"]);
    }

    [Fact]
    public async Task Модели_АккаунтУдалёнПокаШёлЗапрос_ИтогВозвращаетсяБезОшибки()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var http = new CapturingHttpHandler(async _ =>
        {
            await release.Task;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ZaiModels, System.Text.Encoding.UTF8, "application/json") };
        });
        var (setup, router, id) = await CreatedAsync(http);
        var models = router.CallAsync(3, Methods.AccountsModels, $$"""{"accountId":"{{id}}"}""");
        await setup.WaitUntilAsync(() => http.Requests.Count == 1, TestContext.Current.CancellationToken);

        Assert.Null((await router.CallAsync(4, Methods.AccountsDelete, $$"""{"accountId":"{{id}}"}"""))!.Error);
        release.SetResult();
        var result = await models;

        Assert.Null(result!.Error); // статус писать некуда — аккаунт удалён, но список отдан
        Assert.Equal(2, result.Result(ProtocolJson.Wire.AccountsModelsResult).Models.Length);
        Assert.Null(setup.Keys.Store.Find(id));
    }

    [Fact]
    public async Task Модели_НезнакомыйАккаунт_NotSupported()
    {
        var router = await new ResourcesTestSetup().InitializedRouterAsync();

        var response = await router.CallAsync(2, Methods.AccountsModels, """{"accountId":"acc_nope"}""");

        Assert.Equal((int)RpcErrorCode.NotSupported, response!.Error!.Code);
    }
}
