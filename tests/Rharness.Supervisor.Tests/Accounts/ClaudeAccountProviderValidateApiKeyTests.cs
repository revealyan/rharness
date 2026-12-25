using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Accounts;

/// <summary>Validate ключа: GET /v1/models — 200 рабочий, 401/403 протух, сеть и таймаут неизвестны; заголовки как у Anthropic; шлюз — Bearer и свой адрес.</summary>
public class ClaudeAccountProviderValidateApiKeyTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task ValidateAsync_Ключ_200_Рабочий()
    {
        var handler = AccountsTestSetup.Status(HttpStatusCode.OK);
        var setup = new AccountsTestSetup(handler);
        setup.UseApiKey();

        var validation = await setup.Provider.ValidateAsync(AccountsTestSetup.ApiKeyAccount, None);

        Assert.Equal(AccountStatus.Valid, validation.Status);
        Assert.Equal("HTTP 200", validation.Detail);
        Assert.Equal(["https://api.anthropic.com/v1/models"], handler.RequestedUrls);
        Assert.InRange(validation.CheckedAt, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task ValidateAsync_КлючОтклонён_Протух(int code)
    {
        var setup = new AccountsTestSetup(AccountsTestSetup.Status((HttpStatusCode)code));
        setup.UseApiKey();

        var validation = await setup.Provider.ValidateAsync(AccountsTestSetup.ApiKeyAccount, None);

        Assert.Equal(AccountStatus.Invalid, validation.Status);
        Assert.Equal($"Ключ отклонён (HTTP {code}).", validation.Detail);
    }

    [Fact]
    public async Task ValidateAsync_Ключ_ДругойКод_Неизвестно()
    {
        var setup = new AccountsTestSetup(AccountsTestSetup.Status(HttpStatusCode.TooManyRequests));
        setup.UseApiKey();

        var validation = await setup.Provider.ValidateAsync(AccountsTestSetup.ApiKeyAccount, None);

        Assert.Equal(AccountStatus.Unknown, validation.Status);
        Assert.Equal("Сервер ответил HTTP 429.", validation.Detail);
    }

    [Fact]
    public async Task ValidateAsync_Ключ_ЗаголовкиКакУAnthropic()
    {
        HttpMethod? method = null;
        string? keyHeader = null;
        string? versionHeader = null;
        string? authorization = null;
        var handler = new FakeHttpMessageHandler(request =>
        {
            method = request.Method;
            keyHeader = request.Headers.TryGetValues("x-api-key", out var values) ? values.Single() : null;
            versionHeader = request.Headers.TryGetValues("anthropic-version", out var version) ? version.Single() : null;
            authorization = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });
        var setup = new AccountsTestSetup(handler);
        setup.UseApiKey();

        await setup.Provider.ValidateAsync(AccountsTestSetup.ApiKeyAccount, None);

        Assert.Equal(HttpMethod.Get, method);
        Assert.Equal(AccountsTestSetup.ApiKey, keyHeader);
        Assert.Equal("2023-06-01", versionHeader);
        Assert.Null(authorization);
    }

    [Fact]
    public async Task ValidateAsync_КлючШлюза_BearerИСвойАдрес()
    {
        const string token = "gateway-token-abcdefghijklmnopqrstuvwxyz0123456789";
        string? keyHeader = null;
        string? authorization = null;
        var handler = new FakeHttpMessageHandler(request =>
        {
            keyHeader = request.Headers.TryGetValues("x-api-key", out var values) ? values.Single() : null;
            authorization = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });
        var setup = new AccountsTestSetup(handler);
        setup.Environment.Values[ClaudeAccountProvider.AuthTokenVariable] = token;
        setup.Environment.Values[ClaudeAccountProvider.BaseUrlVariable] = "https://gateway.example.com/anthropic/";

        var validation = await setup.Provider.ValidateAsync(AccountsTestSetup.ApiKeyAccount, None);

        Assert.Equal(AccountStatus.Valid, validation.Status);
        Assert.Equal(["https://gateway.example.com/anthropic/v1/models"], handler.RequestedUrls);
        Assert.Null(keyHeader);
        Assert.Equal("Bearer " + token, authorization);
    }

    [Fact]
    public async Task ValidateAsync_Ключ_СетеваяОшибка_НеизвестноСПричиной()
    {
        var handler = FakeHttpMessageHandler.Throwing(
            new HttpRequestException("Ошибка при отправке запроса", new SocketException((int)SocketError.HostUnreachable)));
        var setup = new AccountsTestSetup(handler);
        setup.UseApiKey();

        var validation = await setup.Provider.ValidateAsync(AccountsTestSetup.ApiKeyAccount, None);

        Assert.Equal(AccountStatus.Unknown, validation.Status);
        Assert.StartsWith("Нет связи с сервером: ", validation.Detail);
        Assert.DoesNotContain(AccountsTestSetup.ApiKey, validation.Detail);
    }

    [Fact]
    public async Task ValidateAsync_Ключ_Таймаут_Неизвестно()
    {
        var handler = new FakeHttpMessageHandler(_ => Task.FromException<HttpResponseMessage>(new TaskCanceledException()));
        var setup = new AccountsTestSetup(handler);
        setup.UseApiKey();

        var validation = await setup.Provider.ValidateAsync(AccountsTestSetup.ApiKeyAccount, None);

        Assert.Equal(AccountStatus.Unknown, validation.Status);
        Assert.Equal("Нет ответа за 10 с.", validation.Detail);
    }

    [Fact]
    public async Task ValidateAsync_КлючИсчез_Неизвестно()
    {
        var setup = new AccountsTestSetup(AccountsTestSetup.Status(HttpStatusCode.OK));

        var validation = await setup.Provider.ValidateAsync(AccountsTestSetup.ApiKeyAccount, None);

        Assert.Equal(AccountStatus.Unknown, validation.Status);
        Assert.Equal("Переменная окружения с ключом больше не задана.", validation.Detail);
        Assert.Empty(setup.Http.RequestedUrls);
    }
}
