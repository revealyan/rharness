using System.Net;
using System.Text.Json;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Accounts;

/// <summary>
/// Микрозапрос модели (R0.5c): <c>POST {base}/v1/messages</c> с авторизацией аккаунта (x-api-key / Bearer) и телом
/// model/max_tokens/system/messages; 200 → текст, 401 / сеть / ошибка в теле / пусто → null без исключения; OpenAI — без запроса;
/// выбор маленькой модели по имени; чистка имени от кавычек и точки.
/// </summary>
public class TitleClientTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static readonly ProviderEndpoint Anthropic = ProviderEndpoints.For(AccountProvider.Anthropic, ProviderEndpoints.AnthropicBaseUrl);

    private static readonly ProviderEndpoint Zai = ProviderEndpoints.For(AccountProvider.Zai, ProviderEndpoints.ZaiBaseUrl);

    [Fact]
    public async Task Успех_ПостMessages_ЗаголовкиXApiKey_ТелоЗапроса()
    {
        string? body = null;
        var http = new CapturingHttpHandler(request =>
        {
            body = request.Content!.ReadAsStringAsync(Ct).GetAwaiter().GetResult();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"id":"msg_1","type":"message","role":"assistant","content":[{"type":"text","text":"  План фриланса и семплы. "}],"stop_reason":"end_turn"}""", System.Text.Encoding.UTF8, "application/json"),
            });
        });
        var title = await new TitleClient(http.CreateClient).CompleteAsync(Anthropic, "sk-ant-secret", "claude-haiku-4-5", "системный", "переписка", TitleClient.TitleMaxTokens, Ct);

        Assert.Equal("План фриланса и семплы.", title);
        var request = Assert.Single(http.Requests);
        Assert.Equal(("POST", "https://api.anthropic.com/v1/messages"), (request.Method, request.Uri));
        Assert.Equal("sk-ant-secret", request.Headers["x-api-key"]);
        Assert.Equal(ProviderClient.AnthropicVersion, request.Headers["anthropic-version"]);
        Assert.False(request.Headers.ContainsKey("Authorization"));

        using var json = JsonDocument.Parse(body!);
        Assert.Equal(("claude-haiku-4-5", 30, "системный"), (json.RootElement.GetProperty("model").GetString(), json.RootElement.GetProperty("max_tokens").GetInt32(), json.RootElement.GetProperty("system").GetString()));
        var message = json.RootElement.GetProperty("messages")[0];
        Assert.Equal(("user", "переписка"), (message.GetProperty("role").GetString(), message.GetProperty("content").GetString()));
    }

    [Fact]
    public async Task Zai_Bearer_ПутьОтBaseUrl()
    {
        var http = CapturingHttpHandler.Json(HttpStatusCode.OK, """{"content":[{"type":"text","text":"Имя"}]}""");
        var title = await new TitleClient(http.CreateClient).CompleteAsync(Zai, "zai-secret", "glm-4.5-flash", "s", "u", TitleClient.SummaryMaxTokens, Ct);

        Assert.Equal("Имя", title);
        var request = Assert.Single(http.Requests);
        Assert.Equal(("POST", "https://api.z.ai/api/anthropic/v1/messages"), (request.Method, request.Uri));
        Assert.Equal("Bearer zai-secret", request.Headers["Authorization"]);
        Assert.False(request.Headers.ContainsKey("x-api-key"));
    }

    [Fact]
    public async Task НеудачиМолча_401_Сеть_ОшибкаВТеле_Пусто_OpenAiБезЗапроса()
    {
        Assert.Null(await new TitleClient(CapturingHttpHandler.Json(HttpStatusCode.Unauthorized, """{"type":"error","error":{"type":"authentication_error"}}""").CreateClient)
            .CompleteAsync(Anthropic, "sk-bad", "m", "s", "u", 30, Ct));

        var down = new CapturingHttpHandler(_ => throw new HttpRequestException("connection refused"));
        Assert.Null(await new TitleClient(down.CreateClient).CompleteAsync(Zai, "k", "m", "s", "u", 30, Ct));

        Assert.Null(await new TitleClient(CapturingHttpHandler.Json(HttpStatusCode.OK, """{"type":"error","error":{"type":"overloaded_error"}}""").CreateClient)
            .CompleteAsync(Anthropic, "k", "m", "s", "u", 30, Ct));
        Assert.Null(await new TitleClient(CapturingHttpHandler.Json(HttpStatusCode.OK, """{"content":[]}""").CreateClient)
            .CompleteAsync(Anthropic, "k", "m", "s", "u", 30, Ct));
        Assert.Null(await new TitleClient(CapturingHttpHandler.Json(HttpStatusCode.OK, "not json").CreateClient)
            .CompleteAsync(Anthropic, "k", "m", "s", "u", 30, Ct));
        Assert.Null(await new TitleClient(CapturingHttpHandler.Json(HttpStatusCode.OK, """{"content":[{"type":"text","text":"   "}]}""").CreateClient)
            .CompleteAsync(Anthropic, "k", "m", "s", "u", 30, Ct));

        var openai = CapturingHttpHandler.Json(HttpStatusCode.OK, """{"content":[{"type":"text","text":"x"}]}""");
        Assert.Null(await new TitleClient(openai.CreateClient).CompleteAsync(ProviderEndpoints.For(AccountProvider.Openai, ProviderEndpoints.OpenAiBaseUrl), "k", "gpt-5", "s", "u", 30, Ct));
        Assert.Empty(openai.Requests);
    }

    [Fact]
    public void Модели_СамаяДешёваяПоИмени()
    {
        static ProviderModel[] Models(params string[] ids) => ids.Select(id => new ProviderModel(id, null)).ToArray(); // как ParseModels: отсортировано по id

        Assert.Equal("claude-haiku-4-5", TitleClient.PickModel(AccountProvider.Anthropic, Models("claude-3-5-haiku-20241022", "claude-3-7-haiku-20250219", "claude-haiku-4-5", "claude-sonnet-4-6", "claude-opus-5-5")));
        Assert.Null(TitleClient.PickModel(AccountProvider.Anthropic, Models("claude-sonnet-4-6")));

        // zai: glm-4.5-air (префикс — и -airx), иначе первая без flash/plus/max, иначе null (модель сессии)
        Assert.Equal("glm-4.5-air", TitleClient.PickModel(AccountProvider.Zai, Models("glm-4.5", "glm-4.5-air", "glm-4.5-flash", "glm-4.6", "glm-5.3-flash")));
        Assert.Equal("glm-4.5-airx", TitleClient.PickModel(AccountProvider.Zai, Models("glm-4.5", "glm-4.5-airx", "glm-4.6")));
        Assert.Equal("glm-4.5", TitleClient.PickModel(AccountProvider.Zai, Models("glm-4.5", "glm-4.6", "glm-5")));
        Assert.Equal("glm-5", TitleClient.PickModel(AccountProvider.Zai, Models("glm-4.6-plus", "glm-5")));
        Assert.Null(TitleClient.PickModel(AccountProvider.Zai, Models("glm-4.6-flash", "glm-5-max", "glm-5.3-plus")));
        Assert.Null(TitleClient.PickModel(AccountProvider.Openai, Models("gpt-5")));
        Assert.Null(TitleClient.PickModel(AccountProvider.Anthropic, []));
    }

    [Theory]
    [InlineData("\"Котики и фриланс\"", "Котики и фриланс")]
    [InlineData("«Рефакторинг ядра».", "Рефакторинг ядра")]
    [InlineData("Настройка CI\nвторая строка", "Настройка CI")]
    [InlineData("Сессия", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void ИмяОтМодели_Чистится(string? text, string? expected) =>
        Assert.Equal(expected, SessionTitles.FromAi(text));

    [Fact]
    public void ИмяОтМодели_ДлинноеРежется()
    {
        var longName = new string('я', 80);
        var title = SessionTitles.FromAi(longName);
        Assert.Equal(61, title!.Length);
        Assert.EndsWith("…", title);
    }
}
