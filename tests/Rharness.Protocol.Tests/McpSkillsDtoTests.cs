using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>
/// R0.8b: DTO реестра MCP и skills — запись реестра в живом формате (server.json: packages/remotes/arguments),
/// имена enum на проводе (stdio/http/sse, registry/manual, npm/pypi/oci), маски в list, null-поля не пишутся.
/// </summary>
public class McpSkillsDtoTests
{
    private const string RegistryPage =
        """{"entries":[{"id":"io.github.github/github-mcp-server","name":"GitHub","description":"GitHub MCP","repository":{"url":"https://github.com/github/github-mcp-server","source":"github"},"version":"2.4.2","remotes":[{"type":"streamable-http","url":"https://api.githubcopilot.com/mcp/","headers":[{"name":"Authorization","description":"Bearer token","value":"Bearer {token}","isSecret":true}]}],"packages":[{"registry":"oci","name":"ghcr.io/github/github-mcp-server","version":"2.4.2","runtimeHint":"docker","runtimeArguments":[{"type":"named","name":"-e","value":"GITHUB_PERSONAL_ACCESS_TOKEN={token}","variables":{"token":{"name":"token","format":"string","isSecret":true}}}],"environmentVariables":[{"name":"GITHUB_TOKEN","description":"PAT","format":"string","isSecret":true}]}],"tags":["github","official"]},{"id":"io.github.upstash/context7","name":"Context7","packages":[{"registry":"npm","name":"@upstash/context7-mcp","version":"1.0.25","environmentVariables":[{"name":"CONTEXT7_API_KEY","isSecret":true}]}]}],"nextCursor":"io.github.upstash/context7:1.0.0"}""";

    [Fact]
    public void РеестрMcp_Запись_ФорматServerJson_Roundtrip()
    {
        Json.RoundtripIsEquivalent(RegistryPage, ProtocolJson.Wire.McpRegistryResult);

        var page = JsonSerializer.Deserialize(RegistryPage, ProtocolJson.Wire.McpRegistryResult)!;
        var github = page.Entries[0];
        Assert.Equal(("io.github.github/github-mcp-server", "GitHub", "2.4.2", "io.github.upstash/context7:1.0.0"), (github.Id, github.Name, github.Version, page.NextCursor));
        var remote = github.Remotes![0];
        var header = remote.Headers![0];
        Assert.Equal(("streamable-http", "Authorization", "Bearer {token}", true), (remote.Type, header.Name, header.Value, header.IsSecret));
        var oci = github.Packages![0];
        var runtime = oci.RuntimeArguments![0];
        Assert.Equal((McpPackageRegistry.Oci, "docker", "-e", "GITHUB_PERSONAL_ACCESS_TOKEN={token}"), (oci.Registry, oci.RuntimeHint, runtime.Name, runtime.Value));
        Assert.Equal(("token", true), (runtime.Variables!["token"].Name, runtime.Variables["token"].IsSecret));
        Assert.Equal(("GITHUB_TOKEN", true), (oci.EnvironmentVariables![0].Name, oci.EnvironmentVariables![0].IsSecret));
        var npm = page.Entries[1].Packages![0];
        Assert.Equal((McpPackageRegistry.Npm, "@upstash/context7-mcp", "1.0.25", (string?)null), (npm.Registry, npm.Name, npm.Version, npm.RuntimeHint));
        Assert.Null(npm.RuntimeArguments);
        Assert.Equal(["github", "official"], github.Tags);
    }

    [Fact]
    public void Enum_ИменаНаПроводе()
    {
        Assert.Equal([@"""stdio""", @"""http""", @"""sse"""], new[] { McpTransport.Stdio, McpTransport.Http, McpTransport.Sse }
            .Select(e => JsonSerializer.Serialize(e, ProtocolJson.Wire.McpTransport)));
        Assert.Equal(@"""manual""", JsonSerializer.Serialize(McpSource.Manual, ProtocolJson.Wire.McpSource));
        Assert.Equal([@"""npm""", @"""pypi""", @"""oci"""], new[] { McpPackageRegistry.Npm, McpPackageRegistry.Pypi, McpPackageRegistry.Oci }
            .Select(e => JsonSerializer.Serialize(e, ProtocolJson.Wire.McpPackageRegistry)));
    }

    [Fact]
    public void Серверы_Spec_Params_Roundtrip_NullНеПишется()
    {
        Json.RoundtripIsEquivalent(
            """{"servers":[{"id":"mcp_7f3a9c2d1e4b","name":"context7","transport":"stdio","enabled":true,"source":"registry","command":"npx","args":["-y","@upstash/context7-mcp@1.0.25"],"env":{"CONTEXT7_API_KEY":"…1234"}},{"id":"mcp_0aaaaaaaaaaa","name":"notion","transport":"http","enabled":false,"source":"manual","url":"https://mcp.notion.com/mcp","headers":{"Authorization":"…token"}}]}""",
            ProtocolJson.Wire.McpListResult);
        Json.RoundtripIsEquivalent(
            """{"name":"context7","registryId":"io.github.upstash/context7","registryVersion":"1.0.0","env":{"CONTEXT7_API_KEY":"sk-live-0123456789"}}""",
            ProtocolJson.Wire.McpAddParams);
        Json.RoundtripIsEquivalent("""{"transport":"sse","url":"https://example.com/sse","headers":{"X-Api-Key":"k"}}""", ProtocolJson.Wire.McpServerSpec);
        Json.RoundtripIsEquivalent("""{"id":"mcp_x","name":"new"}""", ProtocolJson.Wire.McpUpdateParams);

        var manual = JsonSerializer.Deserialize("""{"name":"x","spec":{"transport":"stdio","command":"npx"}}""", ProtocolJson.Wire.McpAddParams)!;
        Assert.Equal((null, null, "npx"), (manual.RegistryId, manual.Spec!.Env, manual.Spec.Command));
        Assert.Equal("""{"name":"x","spec":{"transport":"stdio","command":"npx"}}""", JsonSerializer.Serialize(manual, ProtocolJson.Wire.McpAddParams));

        var toggle = JsonSerializer.Deserialize("""{"id":"mcp_x"}""", ProtocolJson.Wire.McpToggleParams)!;
        Assert.Null(toggle.Enabled); // отсутствующий enabled — null: обработчик ответит -32602, а не выключит
    }

    [Fact]
    public void Skills_ИндексМассивом_Список_Roundtrip()
    {
        Json.RoundtripIsEquivalent(
            """[{"id":"anthropics/skills/pdf","name":"pdf","author":"anthropics","source":"anthropics/skills"},{"id":"rh-check","name":"rh-check","description":"Проверка rharness","version":"1.0.0","source":"https://example.com/skills/rh-check.zip"}]""",
            ProtocolJson.Wire.SkillRegistryEntryArray);
        Json.RoundtripIsEquivalent(
            """{"skills":[{"id":"rh-check","name":"rh-check","enabled":true,"description":"Проверка rharness","version":"1.0.0","path":"C:\\rharness-data\\skills\\.claude\\skills\\rh-check"},{"id":"pdf","name":"pdf","enabled":false}]}""",
            ProtocolJson.Wire.SkillsListResult);
        Json.RoundtripIsEquivalent("""{"query":"pdf"}""", ProtocolJson.Wire.SkillsRegistryParams);
        Assert.Null(JsonSerializer.Deserialize("""{}""", ProtocolJson.Wire.SkillsRegistryParams)!.Query);
    }
}
