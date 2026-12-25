using System.Net;
using Rharness.Supervisor.Accounts;

namespace Rharness.Supervisor.Tests.Accounts;

/// <summary>HTTP к провайдеру: проверка ключа (200 / 401 / 403 / 500 / сеть) и список моделей — адреса, заголовки, разбор, кэш.</summary>
public class ProviderClientTests
{
    private const string Key = "sk-test-key-0123456789";

    [Theory]
    [InlineData(AccountProvider.Anthropic, null, "https://api.anthropic.com/v1/models?limit=1", false)]
    [InlineData(AccountProvider.Zai, null, "https://api.z.ai/api/anthropic/v1/models?limit=1", true)]
    [InlineData(AccountProvider.Openai, null, "https://api.openai.com/v1/models?limit=1", true)]
    [InlineData(AccountProvider.Anthropic, "https://proxy.example/", "https://proxy.example/v1/models?limit=1", false)]
    public async Task Проверка_АдресИЗаголовкиПоПровайдеру(AccountProvider provider, string? baseUrl, string expectedUri, bool bearer)
    {
        var http = CapturingHttpHandler.Json(HttpStatusCode.OK, """{"data":[{"id":"m"}]}""");
        var client = new ProviderClient(http.CreateClient);

        var validation = await client.ValidateAsync(provider, baseUrl, Key, TestContext.Current.CancellationToken);

        Assert.Equal(AccountStatus.Valid, validation.Status);
        Assert.Equal("HTTP 200", validation.Detail);
        var request = Assert.Single(http.Requests);
        Assert.Equal(("GET", expectedUri), (request.Method, request.Uri));
        Assert.Equal(bearer ? "Bearer " + Key : null, request.Headers.GetValueOrDefault("Authorization"));
        Assert.Equal(bearer ? null : Key, request.Headers.GetValueOrDefault("x-api-key"));
        Assert.Equal(provider == AccountProvider.Openai ? null : "2023-06-01", request.Headers.GetValueOrDefault("anthropic-version"));
    }

    [Theory]
    [InlineData(401, AccountStatus.Invalid, "Ключ отклонён (HTTP 401).")]
    [InlineData(403, AccountStatus.Invalid, "Ключ отклонён (HTTP 403).")]
    [InlineData(500, AccountStatus.Error, "Сервер ответил HTTP 500.")]
    [InlineData(404, AccountStatus.Error, "Сервер ответил HTTP 404.")]
    public async Task Проверка_КодыОтвета(int status, AccountStatus expected, string detail)
    {
        var client = new ProviderClient(CapturingHttpHandler.Json((HttpStatusCode)status, "{}").CreateClient);

        var validation = await client.ValidateAsync(AccountProvider.Zai, null, Key, TestContext.Current.CancellationToken);

        Assert.Equal((expected, detail), (validation.Status, validation.Detail));
        Assert.InRange(validation.CheckedAt, DateTimeOffset.UtcNow.AddSeconds(-1), DateTimeOffset.UtcNow.AddSeconds(1));
    }

    [Fact]
    public async Task Проверка_НетСвязи_ОшибкаСПричиной_КлючаВТекстеНет()
    {
        var client = new ProviderClient(new CapturingHttpHandler(_ => Task.FromException<HttpResponseMessage>(new HttpRequestException("connection refused"))).CreateClient);

        var validation = await client.ValidateAsync(AccountProvider.Anthropic, null, Key, TestContext.Current.CancellationToken);

        Assert.Equal(AccountStatus.Error, validation.Status);
        Assert.Equal("Нет связи с сервером: connection refused", validation.Detail);
        Assert.DoesNotContain(Key, validation.Detail);
    }

    [Fact]
    public async Task Модели_РазборСортировкаБезПовторов_DisplayName()
    {
        var http = CapturingHttpHandler.Json(HttpStatusCode.OK,
            """{"data":[{"id":"claude-opus-4-6","display_name":"Opus 4.6","max_input_tokens":200000},{"id":"claude-sonnet-4-6","display_name":"Sonnet 4.6"},{"id":"claude-opus-4-6"},{"display_name":"без id"}],"has_more":false}""");
        var client = new ProviderClient(http.CreateClient);

        var models = await client.ListModelsAsync(AccountProvider.Anthropic, null, Key, TestContext.Current.CancellationToken);

        Assert.Equal(
            [new ProviderModel("claude-opus-4-6", "Opus 4.6"), new ProviderModel("claude-sonnet-4-6", "Sonnet 4.6")],
            models);
        Assert.Equal("https://api.anthropic.com/v1/models?limit=1000", Assert.Single(http.Requests).Uri);
    }

    [Fact]
    public async Task Модели_OpenAiФорма_ПутьModels()
    {
        var http = CapturingHttpHandler.Json(HttpStatusCode.OK, """{"object":"list","data":[{"id":"gpt-5","object":"model"},{"id":"gpt-4o","object":"model"}]}""");

        var models = await new ProviderClient(http.CreateClient).ListModelsAsync(AccountProvider.Openai, null, Key, TestContext.Current.CancellationToken);

        Assert.Equal(["gpt-4o", "gpt-5"], models.Select(model => model.Id).ToArray());
        Assert.Equal("https://api.openai.com/v1/models?limit=1000", Assert.Single(http.Requests).Uri);
        Assert.Null(models[0].DisplayName);
    }

    [Fact]
    public async Task Модели_НеУспех_ИсключениеСКодом_БезКлюча()
    {
        var http = CapturingHttpHandler.Json(HttpStatusCode.Forbidden, """{"error":{"message":"denied"}}""");

        var error = await Assert.ThrowsAsync<ProviderHttpException>(
            () => new ProviderClient(http.CreateClient).ListModelsAsync(AccountProvider.Zai, null, Key, TestContext.Current.CancellationToken));

        Assert.Equal((AccountProvider.Zai, 403), (error.Provider, error.StatusCode));
        Assert.Contains("denied", error.BodyTail);
        Assert.DoesNotContain(Key, error.Message);
    }

    [Fact]
    public async Task Модели_БезData_InvalidData()
    {
        var http = CapturingHttpHandler.Json(HttpStatusCode.OK, """{"models":[]}""");

        await Assert.ThrowsAsync<InvalidDataException>(
            () => new ProviderClient(http.CreateClient).ListModelsAsync(AccountProvider.Anthropic, null, Key, TestContext.Current.CancellationToken));
    }
}
