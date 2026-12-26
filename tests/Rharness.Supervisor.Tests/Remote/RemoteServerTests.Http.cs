using System.Net;
using System.Net.Http;
using Rharness.Protocol;
using Rharness.Supervisor.Tests.Host;

namespace Rharness.Supervisor.Tests.Remote;

/// <summary>R0.10a: HTTP сервера remote — страница и файлы с правильными типами, 404 / 405 / 426, заголовки безопасности; отказы handshake (-32050 неверный токен, -32000 не handshake) закрывают соединение.</summary>
public partial class RemoteServerTests
{
    [Fact]
    public async Task Страница_ИФайлы_Типы_Заголовки_404_405_426()
    {
        await using var setup = await new RemoteTestSetup().InitializedAsync();
        var enabled = await setup.EnableAsync();
        var baseUri = RemoteTestSetup.BaseUri(enabled);
        using var http = new HttpClient() { BaseAddress = baseUri };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));

        var page = await http.GetAsync("/", timeout.Token);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal("text/html; charset=utf-8", page.Content.Headers.ContentType!.ToString());
        Assert.Contains("rharness", await page.Content.ReadAsStringAsync(timeout.Token));
        Assert.True(page.Headers.CacheControl!.NoStore);
        Assert.True(page.Headers.Contains("Content-Security-Policy"));
        Assert.Equal("nosniff", page.Headers.GetValues("X-Content-Type-Options").Single());

        var js = await http.GetAsync("/app.js", timeout.Token);
        Assert.Equal(("text/javascript; charset=utf-8", true), (js.Content.Headers.ContentType!.ToString(), (await js.Content.ReadAsStringAsync(timeout.Token)).Contains("remote/handshake")));
        var css = await http.GetAsync("/style.css", timeout.Token);
        Assert.Equal("text/css; charset=utf-8", css.Content.Headers.ContentType!.ToString());

        var head = await http.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/"), timeout.Token);
        Assert.Equal((HttpStatusCode.OK, 0), (head.StatusCode, (await head.Content.ReadAsByteArrayAsync(timeout.Token)).Length));

        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/nope", timeout.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/../Rharness.Supervisor.csproj", timeout.Token)).StatusCode);
        // Allow HttpClient разбирает в коллекцию методов: «GET, HEAD» на проводе → два элемента
        var post = await http.PostAsync("/", new StringContent("x"), timeout.Token);
        Assert.Equal((HttpStatusCode.MethodNotAllowed, "GET, HEAD"), (post.StatusCode, string.Join(", ", post.Content.Headers.Allow)));
        var plain = await http.GetAsync("/ws", timeout.Token);
        Assert.Equal((HttpStatusCode.UpgradeRequired, "GET"), (plain.StatusCode, string.Join(", ", plain.Content.Headers.Allow)));
    }

    [Fact]
    public async Task Handshake_НеверныйТокен_32050_Закрыто_НеНашКлиент()
    {
        await using var setup = await new RemoteTestSetup().InitializedAsync();
        var enabled = await setup.EnableAsync();
        var phone = await PhoneClient.ConnectAsync(RemoteTestSetup.BaseUri(enabled), Ct);
        await using var _ = phone;

        var hello = await phone.HandshakeAsync(enabled.Token[..^1] + (enabled.Token[^1] == 'a' ? 'b' : 'a'));
        Assert.Equal((int)RpcErrorCode.RemoteUnauthorized, hello.Error!.Code);
        Assert.Equal("badToken", hello.Error.Data!.Value.GetProperty("reason").GetString());
        await phone.Closed.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.Equal(0, setup.Hub.Count);
    }

    [Fact]
    public async Task Handshake_НеПервое_32000_Закрыто_БезClientInfo_32602()
    {
        await using var setup = await new RemoteTestSetup().InitializedAsync();
        var enabled = await setup.EnableAsync();
        var baseUri = RemoteTestSetup.BaseUri(enabled);

        var eager = await PhoneClient.ConnectAsync(baseUri, Ct);
        await using var _ = eager;
        var notHandshake = await eager.CallRawAsync(1, Methods.SessionList);
        Assert.Equal((int)RpcErrorCode.NotInitialized, notHandshake.Error!.Code);
        await eager.Closed.WaitAsync(TimeSpan.FromSeconds(5), Ct);

        var noInfo = await PhoneClient.ConnectAsync(baseUri, Ct);
        await using var __ = noInfo;
        var missing = await noInfo.CallRawAsync(1, Methods.RemoteHandshake, Element($$"""{"token":"{{enabled.Token}}"}"""));
        Assert.Equal((int)RpcErrorCode.InvalidParams, missing.Error!.Code);
        await noInfo.Closed.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.Equal(0, setup.Hub.Count);
    }
}
