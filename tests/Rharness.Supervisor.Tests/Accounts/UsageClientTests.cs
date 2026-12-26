using System.Net;
using System.Text;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Accounts;

/// <summary>
/// Лимиты плана (R0.8c): разбор ответов Z.ai (живой формат 2026-12-26) и Claude OAuth из ресерча, заголовки запросов
/// (Bearer, User-Agent claude-code/версия, anthropic-beta), 401 и сеть — ошибка без секрета, кэш 5 минут.
/// </summary>
public class UsageClientTests
{
    private const string ZaiLive =
        """{"code":200,"msg":"Operation successful","data":{"limits":[{"type":"CREDIT_LIMIT","unit":3,"number":5,"usage":28000,"currentValue":4596,"remaining":23403,"percentage":16,"nextResetTime":1798289070108},{"type":"CREDIT_LIMIT","unit":6,"number":1,"usage":140000,"currentValue":32633,"remaining":107366,"percentage":23,"nextResetTime":1798837157999}],"level":"max"},"success":true}""";

    private const string OAuthBody =
        """{"five_hour":{"utilization":33.0,"resets_at":"2026-04-11T07:00:00.528743+00:00"},"seven_day":{"utilization":41.2,"resets_at":"2026-04-14T07:00:00.000000+00:00"},"seven_day_opus":null,"extra_usage":{"is_enabled":false}}""";

    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public void Zai_ЖивойФормат_ОкнаПоЕдиницам_НашаЦифраТочнееих()
    {
        var at = DateTimeOffset.UtcNow;
        var usage = UsageClient.ParseZai(ZaiLive, at);

        Assert.Equal(UsageProvider.Zai, usage.Source);
        Assert.Null(usage.Error);
        Assert.Equal((16.4, DateTimeOffset.FromUnixTimeMilliseconds(1798289070108).UtcDateTime, (double?)null),
            (usage.FiveHour!.UsedPct, usage.FiveHour.ResetsAt, usage.FiveHour.Utilization)); // их 16 отличается на 0,4 — не стоит поля
        Assert.Equal((23.3, DateTimeOffset.FromUnixTimeMilliseconds(1798837157999).UtcDateTime), (usage.Weekly!.UsedPct, usage.Weekly.ResetsAt));
    }

    [Fact]
    public void Zai_ИхПроцентОтличается_ПопадаетВUtilization_НулевойЛимит_НольПроцентов()
    {
        const string json = """{"data":{"limits":[{"type":"TOKENS_LIMIT","unit":3,"number":5,"usage":28000,"currentValue":4700,"percentage":16},{"type":"TIME_LIMIT","unit":5,"number":1,"usage":0,"currentValue":0,"percentage":0}]}}""";
        var usage = UsageClient.ParseZai(json, DateTimeOffset.UtcNow);

        Assert.Equal((16.8, 16.0), (usage.FiveHour!.UsedPct, usage.FiveHour.Utilization)); // 16,8 против 16 — их цифра сохранена
        Assert.Null(usage.Weekly); // месячное окно MCP — не наше
    }

    [Fact]
    public void Zai_НетLimits_Исключение_НеОбъект_Исключение()
    {
        Assert.Throws<InvalidDataException>(() => UsageClient.ParseZai("""{"data":{}}""", DateTimeOffset.UtcNow));
        Assert.Throws<InvalidDataException>(() => UsageClient.ParseZai("[1]", DateTimeOffset.UtcNow));
    }

    [Fact]
    public void OAuth_Формат_ПроцентыУжеПроценты_ПустыеОкна()
    {
        var usage = UsageClient.ParseOAuth(OAuthBody, DateTimeOffset.UtcNow);
        Assert.Equal(UsageProvider.Oauth, usage.Source);
        Assert.Equal((33.0, new DateTime(2026, 4, 11, 7, 0, 0, DateTimeKind.Utc).AddTicks(5287430)), (usage.FiveHour!.UsedPct, usage.FiveHour.ResetsAt));
        Assert.Equal(41.2, usage.Weekly!.UsedPct);

        var empty = UsageClient.ParseOAuth("""{"five_hour":null,"seven_day":null}""", DateTimeOffset.UtcNow);
        Assert.Null(empty.FiveHour);
        Assert.Null(empty.Weekly);
        Assert.Equal(UsageProvider.Oauth, empty.Source);
    }

    [Fact]
    public async Task FetchZai_Bearer_ПутьКвоты_Успех()
    {
        var http = CapturingHttpHandler.Json(HttpStatusCode.OK, ZaiLive);
        var usage = await new UsageClient(http.CreateClient).FetchZaiAsync("https://api.z.ai", "sk-zai-secret", Ct);

        var request = Assert.Single(http.Requests);
        Assert.Equal(("GET", "https://api.z.ai/api/monitor/usage/quota/limit"), (request.Method, request.Uri));
        Assert.Equal("Bearer sk-zai-secret", request.Headers["Authorization"]);
        Assert.Equal("application/json", request.Headers["Accept"]);
        Assert.Equal(16.4, usage.FiveHour!.UsedPct);
    }

    [Fact]
    public async Task FetchZai_401_ОшибкаБезКлюча_Сеть_ОшибкаСвязи()
    {
        var rejected = new UsageClient(CapturingHttpHandler.Json(HttpStatusCode.Unauthorized, """{"error":"bad key"}""").CreateClient);
        var usage = await rejected.FetchZaiAsync("https://api.z.ai", "sk-zai-secret", Ct);
        Assert.Equal(UsageProvider.Zai, usage.Source);
        Assert.Contains("401", usage.Error);
        Assert.DoesNotContain("sk-zai-secret", usage.Error);
        Assert.Null(usage.FiveHour);

        var down = new UsageClient(new CapturingHttpHandler(_ => throw new HttpRequestException("connection refused")).CreateClient);
        var offline = await down.FetchZaiAsync("https://api.z.ai", "sk-zai-secret", Ct);
        Assert.Contains("Нет связи", offline.Error);
        Assert.NotNull(offline.FetchedAt);
    }

    [Fact]
    public async Task FetchOAuth_ЗаголовкиClaudeCode_Успех_429_Троттлинг()
    {
        var http = CapturingHttpHandler.Json(HttpStatusCode.OK, OAuthBody);
        var usage = await new UsageClient(http.CreateClient).FetchOAuthAsync("oauth-token", "2.1.354", Ct);
        Assert.Equal((33.0, 41.2), (usage.FiveHour!.UsedPct, usage.Weekly!.UsedPct));

        var request = Assert.Single(http.Requests);
        Assert.Equal(UsageClient.OAuthUsageUrl, request.Uri);
        Assert.Equal("Bearer oauth-token", request.Headers["Authorization"]);
        Assert.Equal("claude-code/2.1.354", request.Headers["User-Agent"]);
        Assert.Equal(UsageClient.OAuthBeta, request.Headers[UsageClient.OAuthBetaHeader]);

        var throttled = await new UsageClient(CapturingHttpHandler.Json((HttpStatusCode)429, "{}").CreateClient).FetchOAuthAsync("oauth-token", "2.1.354", Ct);
        Assert.Contains("429", throttled.Error);
    }

    [Theory]
    [InlineData("https://api.z.ai/api/anthropic", "https://api.z.ai")]
    [InlineData("https://open.bigmodel.cn/api/anthropic/", "https://open.bigmodel.cn")]
    [InlineData("https://api.anthropic.com", null)]
    [InlineData("not a url", null)]
    [InlineData("", null)]
    public void Origin_ТолькоZaiИZhipu(string baseUrl, string? origin) =>
        Assert.Equal(origin, UsageClient.ZaiOrigin(baseUrl));

    [Fact]
    public void Кэш_ПятьМинут_RefreshМимоИзвестен_Forget()
    {
        var client = new UsageClient(() => throw new InvalidOperationException("сеть не нужна"));
        var at = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
        var fetched = new PlanUsage(new(10), null, UsageProvider.Zai, at);

        Assert.False(client.IsKnown("acc_1"));
        client.Remember("acc_1", fetched);
        Assert.True(client.IsKnown("acc_1"));
        Assert.True(client.TryGetCached("acc_1", at.AddMinutes(4), out var cached));
        Assert.Same(fetched, cached);
        Assert.False(client.TryGetCached("acc_1", at.AddMinutes(6), out _));
        Assert.True(client.IsKnown("acc_1")); // старая запись всё равно значит «спрашивали»

        client.Forget("acc_1");
        Assert.False(client.IsKnown("acc_1"));
    }
}
