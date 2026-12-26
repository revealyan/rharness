using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Mcp;
using Rharness.Supervisor.Tests.Accounts;
using Rharness.Supervisor.Tests.Harnesses;
using static Rharness.Supervisor.Tests.Mcp.McpTestSetup;

namespace Rharness.Supervisor.Tests.Mcp;

/// <summary>
/// Свой реестр MCP: add вручную и из реестра (npm → npx -y name@version, sse-remote), список с масками секретов,
/// конфиг <c>mcp\config.json</c> для <c>--mcp-config</c> (настоящие значения env/headers, у удалённого обязателен type),
/// toggle/remove/update пересобирают файл, ошибки -32602/-32041/-32042.
/// </summary>
public class McpMethodsTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Вручную_СписокСМасками_КонфигСНастоящимиСекретами()
    {
        using var setup = new McpTestSetup();
        var added = await setup.Methods.AddAsync(
            new McpAddParams("context7", new McpServerSpec(McpTransport.Stdio, "npx", ["-y", "@upstash/context7-mcp"], Env: new() { ["CONTEXT7_API_KEY"] = "sk-live-0123456789", ["CACHE"] = "x" })), Ct);

        Assert.Equal((McpSource.Manual, true, "sk-…6789", "…"), (added.Source, added.Enabled, added.Env!["CONTEXT7_API_KEY"], added.Env["CACHE"]));
        Assert.StartsWith("mcp_", added.Id);
        Assert.DoesNotContain("sk-live", JsonSerializer.Serialize(added, ProtocolJson.Wire.McpServerInfo));

        var config = JsonNode.Parse(setup.ConfigJson)!;
        Assert.Equal("npx", config["mcpServers"]!["context7"]!["command"]!.GetValue<string>());
        Assert.Equal("sk-live-0123456789", config["mcpServers"]!["context7"]!["env"]!["CONTEXT7_API_KEY"]!.GetValue<string>());
        Assert.Equal(Path.Combine(setup.Root, "mcp", "config.json"), setup.Block.ConfigPathIfEnabled());
        Assert.True(setup.Secrets.Exists(added.Id));

        var listed = Assert.Single((await setup.Methods.ListAsync(new EmptyResult(), Ct)).Servers);
        Assert.Equal(("sk-…6789", (string?)null), (listed.Env!["CONTEXT7_API_KEY"], listed.Url));
    }

    [Fact]
    public async Task ИзРеестра_NpmИУдалённыйSse_Update_Ошибки()
    {
        using var setup = new McpTestSetup(CapturingHttpHandler.Json(HttpStatusCode.OK, Context7));
        var fromRegistry = await setup.Methods.AddAsync(
            new McpAddParams("ctx", RegistryId: "io.github.upstash/context7", RegistryVersion: "1.0.0", Env: new() { ["CONTEXT7_API_KEY"] = "sk-ctx-0123456789" }), Ct);
        Assert.Equal(McpSource.Registry, fromRegistry.Source);
        Assert.Equal(["-y", "@upstash/context7-mcp@1.0.25"], fromRegistry.Args!);
        Assert.Equal("sk-…6789", fromRegistry.Env!["CONTEXT7_API_KEY"]);

        using var remote = new McpTestSetup(CapturingHttpHandler.Json(HttpStatusCode.OK, NotionRemote));
        var notion = await remote.Methods.AddAsync(new McpAddParams("notion", RegistryId: "ai.notion.com/mcp", Headers: new() { ["Authorization"] = "Bearer secret-token-123" }), Ct);
        Assert.Equal((McpTransport.Sse, "https://mcp.notion.com/sse", "…-123"), (notion.Transport, notion.Url, notion.Headers!["Authorization"]));
        Assert.Equal(("sse", "Bearer secret-token-123"), Entry(remote, "notion", "type", "Authorization"));

        var renamed = await remote.Methods.UpdateAsync(new McpUpdateParams(notion.Id, "notion2", new McpServerSpec(McpTransport.Http, Url: "https://mcp.notion.com/mcp", Headers: new() { ["Authorization"] = "Bearer new-token-123456" })), Ct);
        Assert.Equal(("notion2", McpTransport.Http, "…3456", McpSource.Registry), (renamed.Name, renamed.Transport, renamed.Headers!["Authorization"], renamed.Source));
        Assert.Equal(("http", "Bearer new-token-123456"), Entry(remote, "notion2", "type", "Authorization"));

        await AssertError(() => remote.Methods.AddAsync(new McpAddParams("notion2", new McpServerSpec(McpTransport.Stdio, "npx")), Ct), RpcErrorCode.McpInvalidSpec, reason: "nameTaken");
        await AssertError(() => remote.Methods.AddAsync(new McpAddParams("bad name", new McpServerSpec(McpTransport.Stdio, "npx")), Ct), RpcErrorCode.InvalidParams, field: "name");
        await AssertError(() => remote.Methods.AddAsync(new McpAddParams("workspace", new McpServerSpec(McpTransport.Stdio, "npx")), Ct), RpcErrorCode.InvalidParams, field: "name"); // имя встроенного сервера
        await AssertError(() => remote.Methods.AddAsync(new McpAddParams("no-command", new McpServerSpec(McpTransport.Stdio)), Ct), RpcErrorCode.InvalidParams, field: "spec.command");
        await AssertError(() => remote.Methods.AddAsync(new McpAddParams("bad-url", new McpServerSpec(McpTransport.Http, Url: "ftp://x")), Ct), RpcErrorCode.InvalidParams, field: "spec.url");
        await AssertError(() => remote.Methods.AddAsync(new McpAddParams("nothing"), Ct), RpcErrorCode.InvalidParams, field: "spec");
        await AssertError(() => remote.Methods.ToggleAsync(new McpToggleParams(notion.Id), Ct), RpcErrorCode.InvalidParams, field: "enabled");
        await AssertError(() => remote.Methods.ToggleAsync(new McpToggleParams("mcp_nope", true), Ct), RpcErrorCode.RegistryItemNotFound, kind: "mcpServer");
        await AssertError(() => remote.Methods.RemoveAsync(new McpIdParams("mcp_nope"), Ct), RpcErrorCode.RegistryItemNotFound);
        await AssertError(() => remote.Methods.AddAsync(new McpAddParams(""), Ct), RpcErrorCode.InvalidParams, field: "name");
    }

    [Fact]
    public async Task ToggleУдаляетКонфиг_КогдаНичегоВключённого_RemoveУдаляетСекрет()
    {
        using var setup = new McpTestSetup();
        var first = await setup.Methods.AddAsync(new McpAddParams("a", new McpServerSpec(McpTransport.Stdio, "npx", Env: new() { ["K"] = "v" })), Ct);
        var second = await setup.Methods.AddAsync(new McpAddParams("b", new McpServerSpec(McpTransport.Http, Url: "https://example.com/mcp")), Ct);
        Assert.Equal(["a", "b"], Names(setup));

        var off = await setup.Methods.ToggleAsync(new McpToggleParams(first.Id, false), Ct);
        Assert.False(off.Enabled);
        Assert.Equal(["b"], Names(setup));
        Assert.Single(setup.Secrets.Secrets); // секрет выключенного остаётся — включим снова

        await setup.Methods.ToggleAsync(new McpToggleParams(second.Id, false), Ct);
        Assert.False(setup.FileSystem.FileExists(setup.ConfigPath));
        Assert.Null(setup.Block.ConfigPathIfEnabled());

        await setup.Methods.ToggleAsync(new McpToggleParams(first.Id, true), Ct);
        Assert.True(setup.FileSystem.FileExists(setup.ConfigPath));
        Assert.Equal("v", JsonNode.Parse(setup.ConfigJson)!["mcpServers"]!["a"]!["env"]!["K"]!.GetValue<string>());

        Assert.Equal(new EmptyResult(), await setup.Methods.RemoveAsync(new McpIdParams(first.Id), Ct));
        Assert.Equal(["b"], (await setup.Methods.ListAsync(new EmptyResult(), Ct)).Servers.Select(server => server.Name)); // выключенный b остался
        Assert.False(setup.FileSystem.FileExists(setup.ConfigPath));
        Assert.Empty(setup.Secrets.Secrets); // секрет a удалён вместе с ним
    }

    [Fact]
    public async Task Перезапуск_РеестрИФайлНаМесте()
    {
        using var setup = new McpTestSetup();
        await setup.Methods.AddAsync(new McpAddParams("keep", new McpServerSpec(McpTransport.Stdio, "node", ["server.js"], Env: new() { ["T"] = "token-123456" })), Ct);
        setup.Block.Dispose();
        using var again = new McpBlock(setup.FileSystem, new FakePathProvider(setup.Root), setup.Secrets, () => new HttpClient());
        var kept = Assert.Single((await again.Methods.ListAsync(new EmptyResult(), Ct)).Servers);
        Assert.Equal(("keep", "…3456"), (kept.Name, kept.Env!["T"]));
        Assert.Equal(["server.js"], kept.Args);
    }

    [Fact]
    public async Task Oci_Docker_АргументыРантайма_ПодстановкаПеременной_БезЗначенияПропуск()
    {
        using var setup = new McpTestSetup(CapturingHttpHandler.Json(HttpStatusCode.OK, GitHubOci));
        var github = await setup.Methods.AddAsync(new McpAddParams("github", RegistryId: "io.github.github/github-mcp-server", RegistryVersion: "2.4.2", Env: new() { ["token"] = "ghp_t0ken0123456789" }), Ct);
        Assert.Equal(
            new[] { "run", "-i", "--rm", "-p", "127.0.0.1:8085:8085", "-e", "GITHUB_OAUTH_CALLBACK_PORT=8085", "-e", "GITHUB_PERSONAL_ACCESS_TOKEN=ghp_t0ken0123456789", "ghcr.io/github/github-mcp-server:2.4.2" },
            github.Args!);
        Assert.Equal(("docker", "…6789"), (github.Command, github.Env!["token"]));

        var noToken = await setup.Methods.AddAsync(new McpAddParams("github2", RegistryId: "io.github.github/github-mcp-server"), Ct);
        Assert.Equal(new[] { "run", "-i", "--rm", "-p", "127.0.0.1:8085:8085", "-e", "GITHUB_OAUTH_CALLBACK_PORT=8085", "ghcr.io/github/github-mcp-server:2.4.2" }, noToken.Args!);
        Assert.Null(noToken.Env);
    }

    private static string[] Names(McpTestSetup setup) => JsonNode.Parse(setup.ConfigJson)!["mcpServers"]!.AsObject().Select(pair => pair.Key).ToArray();

    private static (string Type, string Header) Entry(McpTestSetup setup, string name, string typeField, string headerName)
    {
        var entry = JsonNode.Parse(setup.ConfigJson)!["mcpServers"]![name]!;
        return (entry[typeField]!.GetValue<string>(), entry["headers"]![headerName]!.GetValue<string>());
    }

    private static async Task AssertError(Func<Task> call, RpcErrorCode code, string? reason = null, string? field = null, string? kind = null)
    {
        var error = await Assert.ThrowsAsync<RpcException>(call);
        Assert.Equal((int)code, error.Error.Code);
        var data = error.Error.Data!.Value.GetRawText();
        if (reason is not null)
        {
            Assert.Contains($"\"reason\":\"{reason}\"", data);
        }

        if (field is not null)
        {
            Assert.Contains($"\"field\":\"{field}\"", data);
        }

        if (kind is not null)
        {
            Assert.Contains($"\"kind\":\"{kind}\"", data);
        }
    }
}
