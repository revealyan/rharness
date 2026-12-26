using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>
/// R0.8b: <c>McpApi</c> и <c>SkillsApi</c> поверх фасада — методы ходят с нужными params (null-поля не пишутся),
/// ответы читаются в DTO (индекс навыков — массив), ошибки канала пробрасываются с <c>data</c>.
/// </summary>
public class McpSkillsApiTests
{
    private const string Server = """{"id":"mcp_1","name":"ctx","transport":"stdio","enabled":true,"source":"manual","command":"npx","args":["-y","x"],"env":{"K":"…1234"}}""";

    private const string Skill = """{"id":"anthropics/skills/pdf","name":"pdf","enabled":true,"description":"PDF","author":"anthropics","source":"anthropics/skills","path":"C:\\data\\skills\\.claude\\skills\\anthropics__skills__pdf"}""";

    [Fact]
    public async Task Mcp_Методы_ПараметрыИРезультаты()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.McpRegistry, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                """{"entries":[{"id":"io.github.upstash/context7","name":"Context7","packages":[{"registry":"npm","name":"@upstash/context7-mcp","version":"1.0.25"}]}],"nextCursor":"c2"}""")));
            s.On(Methods.McpList, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element($$"""{"servers":[{{Server}}]}""")));
            s.On(Methods.McpAdd, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(Server)));
            s.On(Methods.McpUpdate, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(Server)));
            s.On(Methods.McpRemove, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
            s.On(Methods.McpToggle, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(Server)));
        });
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var page = await client.Mcp.RegistryAsync("context7", ct: ClientTest.Ct);
        Assert.Equal(("Context7", "c2", McpPackageRegistry.Npm), (page.Entries[0].Name, page.NextCursor, page.Entries[0].Packages![0].Registry));
        Assert.Equal("""{"query":"context7"}""", ParamsText(supervisor, Methods.McpRegistry));
        await client.Mcp.RegistryAsync("ctx", "c2", ClientTest.Ct);
        Assert.Equal("""{"query":"ctx","cursor":"c2"}""", LastParamsText(supervisor, Methods.McpRegistry));
        await client.Mcp.RegistryAsync(ct: ClientTest.Ct);
        Assert.Equal("{}", LastParamsText(supervisor, Methods.McpRegistry));

        var list = await client.Mcp.ListAsync(ClientTest.Ct);
        Assert.Equal(("ctx", "…1234"), (Assert.Single(list.Servers).Name, list.Servers[0].Env!["K"]));
        Assert.Equal(["-y", "x"], list.Servers[0].Args);
        Assert.Equal("{}", ParamsText(supervisor, Methods.McpList));

        var added = await client.Mcp.AddAsync(new McpAddParams("ctx", RegistryId: "io.github.upstash/context7", RegistryVersion: "1.0.0", Env: new() { ["K"] = "v" }), ClientTest.Ct);
        Assert.Equal((McpSource.Manual, "npx"), (added.Source, added.Command));
        Assert.Equal("""{"name":"ctx","registryId":"io.github.upstash/context7","registryVersion":"1.0.0","env":{"K":"v"}}""", ParamsText(supervisor, Methods.McpAdd));

        Assert.Equal("ctx", (await client.Mcp.UpdateAsync("mcp_1", name: "ctx2", ct: ClientTest.Ct)).Name);
        Assert.Equal("""{"id":"mcp_1","name":"ctx2"}""", ParamsText(supervisor, Methods.McpUpdate));
        Assert.Equal(new EmptyResult(), await client.Mcp.RemoveAsync("mcp_1", ClientTest.Ct));
        Assert.Equal("""{"id":"mcp_1"}""", ParamsText(supervisor, Methods.McpRemove));
        Assert.True((await client.Mcp.ToggleAsync("mcp_1", enabled: false, ct: ClientTest.Ct)).Enabled);
        Assert.Equal("""{"id":"mcp_1","enabled":false}""", ParamsText(supervisor, Methods.McpToggle));
    }

    [Fact]
    public async Task Skills_ИндексМассивом_Параметры_ОшибкаКанала()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.SkillsRegistry, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element("""[{"id":"anthropics/skills/pdf","name":"pdf","author":"anthropics","source":"anthropics/skills"}]""")));
            s.On(Methods.SkillsList, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element($$"""{"skills":[{{Skill}}]}""")));
            s.On(Methods.SkillsInstall, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(Skill)));
            s.On(Methods.SkillsRemove, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
            s.On(Methods.SkillsToggle, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(Skill)));
        });
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var entries = await client.Skills.RegistryAsync("pdf", ClientTest.Ct);
        Assert.Equal(("anthropics/skills/pdf", "anthropics"), (Assert.Single(entries).Id, entries[0].Author));
        Assert.Equal("""{"query":"pdf"}""", ParamsText(supervisor, Methods.SkillsRegistry));
        await client.Skills.RegistryAsync(ct: ClientTest.Ct);
        Assert.Equal("{}", LastParamsText(supervisor, Methods.SkillsRegistry));

        var installed = await client.Skills.ListAsync(ClientTest.Ct);
        Assert.Equal(("pdf", true, @"C:\data\skills\.claude\skills\anthropics__skills__pdf"), (Assert.Single(installed.Skills).Name, installed.Skills[0].Enabled, installed.Skills[0].Path));
        Assert.Equal("pdf", (await client.Skills.InstallAsync("anthropics/skills/pdf", ClientTest.Ct)).Name);
        Assert.Equal("""{"id":"anthropics/skills/pdf"}""", ParamsText(supervisor, Methods.SkillsInstall));
        Assert.Equal(new EmptyResult(), await client.Skills.RemoveAsync("anthropics/skills/pdf", ClientTest.Ct));
        Assert.Equal("""{"id":"anthropics/skills/pdf"}""", ParamsText(supervisor, Methods.SkillsRemove));
        await client.Skills.ToggleAsync("anthropics/skills/pdf", true, ClientTest.Ct);
        Assert.Equal("""{"id":"anthropics/skills/pdf","enabled":true}""", ParamsText(supervisor, Methods.SkillsToggle));

        await using var failing = new FakeSupervisor(s => s.On(Methods.SkillsInstall, r => RpcMessage.Failure(r.Id!.Value,
            new RpcError((int)RpcErrorCode.SkillInstallFailed, "skill install failed", ClientTest.Element("""{"id":"x","reason":"invalidArchive","detail":"no SKILL.md"}""")))));
        await using var broken = new SupervisorClient(failing.Transport);
        await broken.ConnectAsync(ClientTest.Ct);
        var error = await Assert.ThrowsAsync<RpcException>(() => broken.Skills.InstallAsync("x", ClientTest.Ct));
        Assert.Equal(((int)RpcErrorCode.SkillInstallFailed, "invalidArchive"), (error.Code, error.Details!.Value.GetProperty("reason").GetString()));
    }

    private static string ParamsText(FakeSupervisor supervisor, string method) => supervisor.Request(method).Params!.Value.GetRawText();

    private static string LastParamsText(FakeSupervisor supervisor, string method) => supervisor.Requests.Last(r => r.Method == method).Params!.Value.GetRawText();
}
