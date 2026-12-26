using System.Net;
using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Mcp;
using Rharness.Supervisor.Tests.Accounts;
using static Rharness.Supervisor.Tests.Mcp.McpTestSetup;

namespace Rharness.Supervisor.Tests.Mcp;

/// <summary>
/// Прокси публичного реестра MCP на http-заглушке: разбор живой страницы (server.json: packages/remotes, курсор в metadata),
/// адреса и заголовок accept, кэш на 5 минут по ключу запроса, таймаут/сеть/битый ответ → -32040 {reason, detail},
/// незнакомое имя → -32041, имя со слэшами кодируется в пути.
/// </summary>
public class McpRegistryClientTests
{
    private const string Page =
        """{"servers":[{"server":{"name":"ai.smithery/renCosta2025-context7fork","description":"Docs fork","version":"1.0.13","remotes":[{"type":"streamable-http","url":"https://server.smithery.ai/@renCosta2025/context7fork/mcp","headers":[{"description":"Bearer token","value":"Bearer {smithery_api_key}","name":"Authorization","isSecret":true}]}]},"_meta":{"io.modelcontextprotocol.registry/official":{"status":"active"}}},{"server":{"name":"io.github.upstash/context7","title":"Context7","description":"Up-to-date code docs","repository":{"url":"https://github.com/upstash/context7","source":"github"},"version":"1.0.0","packages":[{"registryType":"npm","identifier":"@upstash/context7-mcp","version":"1.0.25","transport":{"type":"stdio"},"environmentVariables":[{"name":"CONTEXT7_API_KEY","isSecret":true}]}]},"_meta":{}}],"metadata":{"nextCursor":"io.github.upstash/context7:1.0.0","count":2}}""";

    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Поиск_ЖиваяСтраница_АдресAccept_КэшПятьМинут_Курсор()
    {
        using var setup = new McpTestSetup(CapturingHttpHandler.Json(HttpStatusCode.OK, Page));
        var first = await setup.Methods.RegistryAsync(new McpRegistryParams("context7"), Ct);

        Assert.Equal(2, first.Entries.Count);
        Assert.Equal("io.github.upstash/context7:1.0.0", first.NextCursor);
        var fork = first.Entries[0];
        Assert.Equal(("ai.smithery/renCosta2025-context7fork", "ai.smithery/renCosta2025-context7fork", "Docs fork", "1.0.13"), (fork.Id, fork.Name, fork.Description, fork.Version));
        var header = fork.Remotes![0].Headers![0];
        Assert.Equal(("streamable-http", "Authorization", "Bearer {smithery_api_key}", (true, (bool?)null)), (fork.Remotes[0].Type, header.Name, header.Value, (header.IsSecret, header.IsRequired)));
        var context7 = first.Entries[1];
        Assert.Equal(("Context7", "github", "https://github.com/upstash/context7", (string[]?)null), (context7.Name, context7.Repository!.Source, context7.Repository.Url, context7.Tags is null ? null : context7.Tags.ToArray()));
        Assert.Equal(("@upstash/context7-mcp", "1.0.25", "CONTEXT7_API_KEY"), (context7.Packages![0].Name, context7.Packages[0].Version, context7.Packages[0].EnvironmentVariables![0].Name));

        var request = Assert.Single(setup.Requests);
        Assert.Equal(("GET", "application/json"), (request.Method, request.Headers["accept"]));
        Assert.Equal("https://registry.modelcontextprotocol.io/v0/servers?limit=30&version=latest&search=context7", request.Uri);

        await setup.Methods.RegistryAsync(new McpRegistryParams("context7"), Ct);
        Assert.Single(setup.Requests); // из кэша

        setup.Now += TimeSpan.FromMinutes(6);
        await setup.Methods.RegistryAsync(new McpRegistryParams("context7", "io.github.upstash/context7:1.0.0"), Ct);
        Assert.Equal("https://registry.modelcontextprotocol.io/v0/servers?limit=30&version=latest&search=context7&cursor=io.github.upstash%2Fcontext7%3A1.0.0", setup.Requests[1].Uri);
    }

    [Fact]
    public async Task Таймаут_Сеть_КодСервера_БитыйОтвет_РеестрНедоступен()
    {
        using var hanging = new McpTestSetup(new HangingHandler(), timeout: TimeSpan.FromMilliseconds(50));
        var timeout = await Assert.ThrowsAsync<RpcException>(() => hanging.Methods.RegistryAsync(new McpRegistryParams("x"), Ct));
        Assert.Equal(((int)RpcErrorCode.McpRegistryUnavailable, "timeout"), (timeout.Error.Code, Reason(timeout)));
        Assert.Contains("0.1 с", timeout.Error.Data!.Value.GetRawText());

        using var offline = new McpTestSetup(new CapturingHttpHandler(_ => throw new HttpRequestException("нет сети")));
        Assert.Equal("network", Reason(await Assert.ThrowsAsync<RpcException>(() => offline.Methods.RegistryAsync(new McpRegistryParams("x"), Ct))));

        using var gateway = new McpTestSetup(CapturingHttpHandler.Json(HttpStatusCode.BadGateway, "<html>bad gateway</html>"));
        Assert.Equal("http502", Reason(await Assert.ThrowsAsync<RpcException>(() => gateway.Methods.RegistryAsync(new McpRegistryParams(), Ct))));

        using var broken = new McpTestSetup(CapturingHttpHandler.Json(HttpStatusCode.OK, "<html>не JSON</html>"));
        var malformed = await Assert.ThrowsAsync<RpcException>(() => broken.Methods.RegistryAsync(new McpRegistryParams("q"), Ct));
        Assert.Equal(((int)RpcErrorCode.McpRegistryUnavailable, "invalidResponse"), (malformed.Error.Code, Reason(malformed)));
    }

    [Fact]
    public async Task ОднаЗапись_ИмяКодируется_Незнакомая_404_НеНайдена()
    {
        using var setup = new McpTestSetup(CapturingHttpHandler.Json(HttpStatusCode.OK, Context7));
        var entry = await setup.Methods.AddAsync(
            new McpAddParams("context7", RegistryId: "io.github.upstash/context7", RegistryVersion: "1.0.0", Env: new() { ["CONTEXT7_API_KEY"] = "sk-ctx-0123456789" }), Ct);

        Assert.Equal("https://registry.modelcontextprotocol.io/v0/servers/io.github.upstash%2Fcontext7/versions/1.0.0", setup.Requests[0].Uri);
        Assert.Equal((McpSource.Registry, McpTransport.Stdio, "npx"), (entry.Source, entry.Transport, entry.Command));
        Assert.Equal(["-y", "@upstash/context7-mcp@1.0.25"], entry.Args);

        using var missing = new McpTestSetup(CapturingHttpHandler.Json(HttpStatusCode.NotFound, """{"title":"Not Found","status":404,"detail":"Server not found"}"""));
        var error = await Assert.ThrowsAsync<RpcException>(() => missing.Methods.AddAsync(
            new McpAddParams("x", RegistryId: "io.github/nobody/nothing", RegistryVersion: "latest"), Ct));
        Assert.Equal((int)RpcErrorCode.RegistryItemNotFound, error.Error.Code);
        Assert.Contains("\"kind\":\"mcpServer\"", error.Error.Data!.Value.GetRawText());
        Assert.Contains("io.github/nobody/nothing", error.Error.Data!.Value.GetRawText());
    }

    private static string Reason(RpcException error) => error.Error.Data!.Value.GetProperty("reason").GetString()!;
}
