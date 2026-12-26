using System.Net;
using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Tests.Accounts;
using CoreProvider = Rharness.Supervisor.Accounts.AccountProvider;
using CoreKind = Rharness.Supervisor.Accounts.AccountKind;
using CoreSource = Rharness.Supervisor.Accounts.AccountSource;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// <c>accounts/usage</c> в реестре (R0.8c): именованный ключ Z.ai → квота (кэш 5 минут, <c>refresh</c> мимо), ключ Anthropic —
/// <c>source: none</c> без запроса, native-ключ из env — Z.ai только с Z.ai-адресом, native OAuth — токен из
/// <c>.credentials.json</c> (протухший — без запроса), незнакомый аккаунт и пустой id — ошибки; UsageMonitor опрашивает
/// только живые и «спрошенные» аккаунты и шлёт <c>accounts/usageChanged</c>.
/// </summary>
public class UsageMethodsTests
{
    private const string ZaiLive =
        """{"code":200,"data":{"limits":[{"type":"CREDIT_LIMIT","unit":3,"number":5,"usage":28000,"currentValue":4596,"percentage":16,"nextResetTime":1798289070108},{"type":"CREDIT_LIMIT","unit":6,"number":1,"usage":140000,"currentValue":32633,"percentage":23,"nextResetTime":1798837157999}]},"success":true}""";

    private const string CredentialsPath = @"C:\Users\tester\.claude\.credentials.json";

    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static ResourcesTestSetup Setup(string? json = null) =>
        new(keysHttp: CapturingHttpHandler.Json(HttpStatusCode.OK, json ?? ZaiLive));

    private static async Task<MethodRouter> RouterAsync(ResourcesTestSetup setup)
    {
        var router = setup.CreateRouter();
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);
        return router;
    }

    private static Task<RpcMessage?> UsageAsync(MethodRouter router, string parms) => router.CallAsync(2, Methods.AccountsUsage, parms);

    [Fact]
    public async Task ИменованныйКлючZai_Квота_КэшПятьМинут_RefreshМимо()
    {
        var setup = Setup();
        var zai = setup.Keys.AddKey(CoreProvider.Zai);
        var router = await RouterAsync(setup);

        var first = await UsageAsync(router, $$"""{"accountId":"{{zai.Id}}"}""");
        Assert.Null(first!.Error);
        var usage = first.Result(ProtocolJson.Wire.AccountsUsageResult);
        Assert.Equal((zai.Id, UsageSource.Zai, 16.4, 23.3), (usage.AccountId, usage.Source, usage.FiveHour!.UsedPct, usage.Weekly!.UsedPct));
        Assert.NotNull(usage.FetchedAt);
        var request = Assert.Single(setup.Keys.Http.Requests);
        Assert.Equal(("GET", "https://api.z.ai/api/monitor/usage/quota/limit"), (request.Method, request.Uri));

        var second = await UsageAsync(router, $$"""{"accountId":"{{zai.Id}}"}""");
        Assert.Equal(usage.FetchedAt, second!.Result(ProtocolJson.Wire.AccountsUsageResult).FetchedAt); // из кэша
        Assert.Single(setup.Keys.Http.Requests);

        var refreshed = await UsageAsync(router, $$"""{"accountId":"{{zai.Id}}","refresh":true}""");
        Assert.Null(refreshed!.Error);
        Assert.Equal(2, setup.Keys.Http.Requests.Count);
        Assert.True(setup.Accounts.IsUsageWatched(zai.Id));
    }

    [Fact]
    public async Task КлючAnthropic_SourceNone_БезЗапроса_ИЗaiСДругимАдресом_ТожеNone()
    {
        var setup = Setup();
        var anthropic = setup.Keys.AddKey(CoreProvider.Anthropic);
        var elsewhere = setup.Keys.AddKey(CoreProvider.Zai, "https://proxy.example.com/api/anthropic");
        var router = await RouterAsync(setup);

        foreach (var id in new[] { anthropic.Id, elsewhere.Id })
        {
            var response = await UsageAsync(router, $$"""{"accountId":"{{id}}"}""");
            var usage = response!.Result(ProtocolJson.Wire.AccountsUsageResult);
            Assert.Equal((id, UsageSource.None, (DateTime?)null, (string?)null), (usage.AccountId, usage.Source, usage.FetchedAt, usage.Error));
            Assert.Null(usage.FiveHour);
        }

        Assert.Empty(setup.Keys.Http.Requests);
        Assert.False(setup.Accounts.IsUsageWatched(anthropic.Id));
    }

    [Fact]
    public async Task NativeКлючИзEnv_ZaiАрес_КвотаПоКлючу_ИнойАдрес_None()
    {
        var setup = Setup();
        setup.Provider.Accounts.Add(ResourcesTestSetup.ApiKeyAccount);
        setup.Keys.Environment.Values[ClaudeAccountProvider.AuthTokenVariable] = "env-zai-key";
        var router = await RouterAsync(setup);

        setup.Keys.Environment.Values[ClaudeAccountProvider.BaseUrlVariable] = "https://api.z.ai/api/anthropic";
        var zai = (await UsageAsync(router, """{"accountId":"claude:apiKey"}"""))!.Result(ProtocolJson.Wire.AccountsUsageResult);
        Assert.Equal((UsageSource.Zai, 16.4), (zai.Source, zai.FiveHour!.UsedPct));
        Assert.Equal("Bearer env-zai-key", Assert.Single(setup.Keys.Http.Requests).Headers["Authorization"]);

        setup.Keys.Environment.Values[ClaudeAccountProvider.BaseUrlVariable] = "https://api.anthropic.com";
        setup.Keys.Usage.Forget("claude:apiKey");
        var none = (await UsageAsync(router, """{"accountId":"claude:apiKey"}"""))!.Result(ProtocolJson.Wire.AccountsUsageResult);
        Assert.Equal(UsageSource.None, none.Source);
        Assert.Single(setup.Keys.Http.Requests);
    }

    [Fact]
    public async Task NativeOAuth_ТокенИзРодногоКонфига_ЗапросSClaudeCode_Протухший_БезЗапроса_НетФайла_Ошибка()
    {
        var setup = Setup("""{"five_hour":{"utilization":33.0,"resets_at":"2026-04-11T07:00:00+00:00"},"seven_day":null}""");
        setup.Provider.Accounts.Add(ResourcesTestSetup.OAuthAccount);
        setup.Keys.Environment.Values[ClaudeConfigPaths.HomeVariable] = @"C:\Users\tester";
        var router = await RouterAsync(setup);
        var valid = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeMilliseconds();

        // файла нет — ошибка без запроса
        var missing = (await UsageAsync(router, """{"accountId":"claude:oauth"}"""))!.Result(ProtocolJson.Wire.AccountsUsageResult);
        Assert.Equal(UsageSource.Oauth, missing.Source);
        Assert.StartsWith("Вход через OAuth", missing.Error);
        Assert.Empty(setup.Keys.Http.Requests);

        // протухший токен — не дёргаем провайдера (refresh одноразовый, его тратит только Claude Code)
        var expired = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeMilliseconds();
        setup.Keys.FileSystem.WriteAllText(CredentialsPath, $$$"""{"claudeAiOauth":{"accessToken":"oauth-secret","refreshToken":"r","expiresAt":{{{expired}}}}}""");
        var stale = (await UsageAsync(router, """{"accountId":"claude:oauth","refresh":true}"""))!.Result(ProtocolJson.Wire.AccountsUsageResult);
        Assert.Contains("истёк", stale.Error);
        Assert.Empty(setup.Keys.Http.Requests);

        // живой токен — запрос с User-Agent claude-code/<версия из каталога>, окно five_hour прочитано
        setup.Keys.FileSystem.WriteAllText(CredentialsPath, $$$"""{"claudeAiOauth":{"accessToken":"oauth-secret","refreshToken":"r","expiresAt":{{{valid}}}}}""");
        var live = (await UsageAsync(router, """{"accountId":"claude:oauth","refresh":true}"""))!.Result(ProtocolJson.Wire.AccountsUsageResult);
        Assert.Null(live.Error);
        Assert.Equal((UsageSource.Oauth, 33.0, (UsageWindow?)null), (live.Source, live.FiveHour!.UsedPct, live.Weekly));
        var request = Assert.Single(setup.Keys.Http.Requests);
        Assert.Equal((UsageClient.OAuthUsageUrl, "claude-code/" + HarnessCatalog.ClaudeCodeVersion), (request.Uri, request.Headers["User-Agent"]));
        Assert.Equal("Bearer oauth-secret", request.Headers["Authorization"]);
    }

    [Fact]
    public async Task НезнакомыйАккаунт_AccountNotFound_ПустойId_InvalidParams()
    {
        var router = await RouterAsync(Setup());

        var unknown = await UsageAsync(router, """{"accountId":"acc_nope"}""");
        Assert.Equal((int)RpcErrorCode.AccountNotFound, unknown!.Error!.Code);

        var missing = await UsageAsync(router, "{}");
        Assert.Equal((int)RpcErrorCode.InvalidParams, missing!.Error!.Code);
        Assert.Contains("\"accountId\"", missing.Error.Data!.Value.GetRawText());
    }

    [Fact]
    public async Task Монитор_ОпрашиваетЖивыеСпросенныеАккаунты_УведомлениеUsageChanged()
    {
        var setup = Setup();
        var zai = setup.Keys.AddKey(CoreProvider.Zai, name: "Z");
        var other = setup.Keys.AddKey(CoreProvider.Zai, name: "Другой");
        var router = await RouterAsync(setup);
        await UsageAsync(router, $$"""{"accountId":"{{zai.Id}}"}"""); // спросили — теперь «наблюдается»
        Assert.Single(setup.Keys.Http.Requests);

        var live = new HashSet<string>(StringComparer.Ordinal);
        await using var monitor = new UsageMonitor(setup.Accounts, () => live, setup.Outbound);

        await monitor.PollAsync(Ct);
        Assert.Single(setup.Keys.Http.Requests); // живых сессий нет — опрос пуст

        live.Add(zai.Id);
        live.Add(other.Id); // живая, но лимиты не просили — не трогаем
        live.Add("acc_gone"); // живая, незнакомая — не ошибка
        await monitor.PollAsync(Ct);
        Assert.Equal(2, setup.Keys.Http.Requests.Count);

        var changed = setup.Notifications(Methods.AccountsUsageChanged, ProtocolJson.Wire.AccountsUsageChangedNotification);
        var notification = Assert.Single(changed);
        Assert.Equal((zai.Id, 16.4, UsageSource.Zai), (notification.AccountId, notification.Usage.FiveHour!.UsedPct, notification.Usage.Source));
    }
}
