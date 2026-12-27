using System.Text.Json.Nodes;
using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Host;
using CoreStatus = Rharness.Supervisor.Accounts.AccountStatus;
using HarnessAccount = Rharness.Supervisor.Accounts.AccountInfo;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// accounts/detect, accounts/list, accounts/validate на фейках: detect → найденное и кэш (маска секрета в detail),
/// list — кэш, validate → итог микрозапроса (200 valid, 401 invalid) или ACCOUNT_NOT_FOUND / HARNESS_NOT_INSTALLED.
/// login — AccountsLoginTests.
/// </summary>
public class AccountsMethodsTests
{
    private const string DetectClaude = """{"harness":"claude"}""";

    private static HarnessAccount OAuth => ResourcesTestSetup.OAuthAccount;

    private static HarnessAccount ApiKey => ResourcesTestSetup.ApiKeyAccount;

    [Fact]
    public async Task Detect_НезнакомыйХарнес_HarnessUnknown()
    {
        var router = await new ResourcesTestSetup().InitializedRouterAsync();

        var response = await router.CallAsync(2, Methods.AccountsDetect, """{"harness":"gemini"}""");

        Assert.Equal((int)RpcErrorCode.HarnessUnknown, response!.Error!.Code);
        Assert.Contains("\"harness\":\"gemini\"", response.Error.Data!.Value.GetRawText());
    }

    [Fact]
    public async Task Detect_ВозвращаетНайденноеИЗаполняетКэш()
    {
        var setup = new ResourcesTestSetup();
        setup.Provider.Accounts.Add(ApiKey);
        setup.Provider.Accounts.Add(OAuth);
        var router = await setup.InitializedRouterAsync();

        var detected = await router.CallAsync(2, Methods.AccountsDetect, DetectClaude);
        var listed = await router.CallAsync(3, Methods.AccountsList);

        Assert.Null(detected!.Error);
        var expected = JsonNode.Parse(
            """{"accounts":[{"id":"claude:apiKey","harness":"claude","name":"Claude Code (ANTHROPIC_API_KEY)","kind":"native","source":"env","status":"unknown","detail":"переменная окружения ANTHROPIC_API_KEY · sk-…1234"},{"id":"claude:oauth","harness":"claude","name":"Tester","kind":"native","source":"config","status":"unknown","detail":"C:\\Users\\tester\\.claude\\.credentials.json"}]}""");
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(detected.Result!.Value.GetRawText())), detected.Result.Value.GetRawText());
        Assert.Equal(detected.Result.Value.GetRawText(), listed!.Result!.Value.GetRawText());
    }

    /// <summary>Первый запуск из коробки: list до всякого detect читает родные конфиги сам; повторный list — уже из кэша.</summary>
    [Fact]
    public async Task List_ПриПустомКэшеДелаетDetectСам_ПотомОтдаётКэш()
    {
        var setup = new ResourcesTestSetup();
        setup.Provider.Accounts.Add(OAuth);
        var router = await setup.InitializedRouterAsync();

        var first = (await router.CallAsync(2, Methods.AccountsList))!.Result(ProtocolJson.Wire.AccountsResult);
        Assert.Equal("claude:oauth", Assert.Single(first.Accounts).Id);

        setup.Provider.Accounts.Add(ApiKey); // после первого list — не увидит, detect не повторяется
        var second = (await router.CallAsync(3, Methods.AccountsList))!.Result(ProtocolJson.Wire.AccountsResult);
        Assert.Equal("claude:oauth", Assert.Single(second.Accounts).Id);

        await router.CallAsync(4, Methods.AccountsDetect, DetectClaude);
        Assert.Equal(2, (await router.CallAsync(5, Methods.AccountsList))!.Result(ProtocolJson.Wire.AccountsResult).Accounts.Length);
    }

    [Fact]
    public async Task Detect_ПропавшийЗабывается_СтатусПроверенногоСохраняется()
    {
        var setup = new ResourcesTestSetup();
        setup.InstallClaude();
        setup.Provider.Accounts.Add(OAuth);
        setup.Provider.Accounts.Add(ApiKey);
        setup.Provider.OnValidate = (_, _) => Task.FromResult(new AccountValidation(CoreStatus.Valid, "HTTP 200", DateTimeOffset.UtcNow));
        var router = await setup.InitializedRouterAsync();
        await router.CallAsync(2, Methods.AccountsDetect, DetectClaude);
        await router.CallAsync(3, Methods.AccountsValidate, """{"accountId":"claude:apiKey"}""");
        setup.Provider.Accounts.RemoveAt(0);

        var again = (await router.CallAsync(4, Methods.AccountsDetect, DetectClaude))!.Result(ProtocolJson.Wire.AccountsResult);

        var key = Assert.Single(again.Accounts);
        Assert.Equal("claude:apiKey", key.Id);
        Assert.Equal(Rharness.Protocol.AccountStatus.Valid, key.Status);
        Assert.Equal("переменная окружения ANTHROPIC_API_KEY · sk-…1234 · HTTP 200", key.Detail);
    }

    [Theory]
    [InlineData(200, Rharness.Protocol.AccountStatus.Valid, "HTTP 200")]
    [InlineData(401, Rharness.Protocol.AccountStatus.Invalid, "Ключ отклонён (HTTP 401).")]
    public async Task Validate_ИтогМикрозапроса_ВРезультатИКэш(int http, Rharness.Protocol.AccountStatus status, string detail)
    {
        var setup = new ResourcesTestSetup();
        setup.InstallClaude();
        setup.Provider.Accounts.Add(ApiKey);
        setup.Provider.OnValidate = (_, _) => Task.FromResult(
            new AccountValidation(http == 200 ? CoreStatus.Valid : CoreStatus.Invalid, detail, DateTimeOffset.UtcNow));
        var router = await setup.InitializedRouterAsync();
        await router.CallAsync(2, Methods.AccountsDetect, DetectClaude);
        var before = DateTime.UtcNow;

        var response = await router.CallAsync(3, Methods.AccountsValidate, """{"accountId":"claude:apiKey"}""");

        var result = response!.Result(ProtocolJson.Wire.AccountsValidateResult);
        Assert.Equal(status, result.Status);
        Assert.Equal(detail, result.Detail);
        Assert.InRange(result.CheckedAt, before.AddSeconds(-1), DateTime.UtcNow.AddSeconds(1));
        var cached = Assert.Single((await router.CallAsync(4, Methods.AccountsList))!.Result(ProtocolJson.Wire.AccountsResult).Accounts);
        Assert.Equal(status, cached.Status);
        Assert.EndsWith(detail, cached.Detail);
    }

    [Fact]
    public async Task Validate_НезнакомыйАккаунт_AccountNotFound()
    {
        var router = await new ResourcesTestSetup().InitializedRouterAsync();

        var response = await router.CallAsync(2, Methods.AccountsValidate, """{"accountId":"claude:oauth"}""");

        Assert.Equal((int)RpcErrorCode.AccountNotFound, response!.Error!.Code);
        Assert.Contains("\"accountId\":\"claude:oauth\"", response.Error.Data!.Value.GetRawText());
    }

    [Fact]
    public async Task Validate_ХарнесНеУстановлен_HarnessNotInstalled()
    {
        var setup = new ResourcesTestSetup();
        setup.Provider.Accounts.Add(OAuth);
        var router = await setup.InitializedRouterAsync();
        await router.CallAsync(2, Methods.AccountsDetect, DetectClaude);

        var response = await router.CallAsync(3, Methods.AccountsValidate, """{"accountId":"claude:oauth"}""");

        Assert.Equal((int)RpcErrorCode.HarnessNotInstalled, response!.Error!.Code);
        Assert.Contains("\"harness\":\"claude\"", response.Error.Data!.Value.GetRawText());
    }
}
