using System.Net;
using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Tests.Accounts;
using Rharness.Supervisor.Tests.Mcp;
using Rharness.Supervisor.Tests.Skills;
using Rharness.Supervisor.Tests.Sessions;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// Регистрация <c>mcp/*</c> и <c>skills/*</c> в реестре (R0.8b): без блоков — заглушки NOT_SUPPORTED, с блоками — настоящие
/// обработчики (пустые реестры, ошибки реестра -32040/-32043, обязательные поля -32602) — та же проводка, что в Program.cs.
/// </summary>
public class SupervisorMethodsMcpSkillsTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task БезБлоков_ВсеМетоды_NotSupported()
    {
        var router = await new ResourcesTestSetup().InitializedRouterAsync();
        var names = SupervisorMethods.McpMethodNames.Concat(SupervisorMethods.SkillsMethodNames);
        Assert.Equal(11, names.Count());
        Assert.Contains(Methods.McpRegistry, names);
        Assert.Contains(Methods.SkillsInstall, names);

        foreach (var method in names)
        {
            var response = await router.CallAsync(2, method);
            Assert.Equal((int)RpcErrorCode.NotSupported, response!.Error!.Code);
        }
    }

    [Fact]
    public async Task СБлоками_ПустыеРеестры_ОшибкиРеестра_ОбязательныеПоля()
    {
        using var mcp = new McpTestSetup(CapturingHttpHandler.Json(HttpStatusCode.InternalServerError, "down"));
        var skills = new SkillsTestSetup(_ => new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent("down") });
        var setup = new ResourcesTestSetup();
        var router = SupervisorMethods.CreateRouter(setup.Sessions.Manager, setup.Accounts, setup.HarnessMethods, setup.Detector.Detector, null, null, null, mcp: mcp.Methods, skills: skills.Methods);
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var servers = await router.CallAsync(2, Methods.McpList);
        Assert.Null(servers!.Error);
        Assert.Empty(servers.Result(ProtocolJson.Wire.McpListResult).Servers);

        var installed = await router.CallAsync(3, Methods.SkillsList);
        Assert.Null(installed!.Error);
        Assert.Empty(installed.Result(ProtocolJson.Wire.SkillsListResult).Skills);

        var registry = await router.CallAsync(4, Methods.McpRegistry, """{"query":"x"}""");
        Assert.Equal((int)RpcErrorCode.McpRegistryUnavailable, registry!.Error!.Code);
        Assert.Contains("\"reason\":\"http500\"", registry.Error.Data!.Value.GetRawText());

        var index = await router.CallAsync(5, Methods.SkillsRegistry);
        Assert.Equal((int)RpcErrorCode.SkillsRegistryUnavailable, index!.Error!.Code);
        Assert.Contains("\"reason\":\"http502\"", index.Error.Data!.Value.GetRawText());

        foreach (var (method, field) in new[] { (Methods.McpToggle, "id"), (Methods.McpRemove, "id"), (Methods.McpAdd, "name"), (Methods.SkillsInstall, "id"), (Methods.SkillsToggle, "id") })
        {
            var response = await router.CallAsync(6, method, "{}");
            Assert.Equal((int)RpcErrorCode.InvalidParams, response!.Error!.Code);
            Assert.Contains($"\"field\":\"{field}\"", response.Error.Data!.Value.GetRawText());
        }

        // сервер есть, но enabled не задан — -32602 по полю enabled, а не «выключить»
        var added = await router.CallAsync(7, Methods.McpAdd, """{"name":"ctx","spec":{"transport":"http","url":"https://example.com/mcp"}}""");
        var id = added!.Result(ProtocolJson.Wire.McpServerInfo).Id;
        var noEnabled = await router.CallAsync(8, Methods.McpToggle, $$"""{"id":"{{id}}"}""");
        Assert.Equal((int)RpcErrorCode.InvalidParams, noEnabled!.Error!.Code);
        Assert.Contains("\"field\":\"enabled\"", noEnabled.Error.Data!.Value.GetRawText());
        var missing = await router.CallAsync(9, Methods.McpToggle, """{"id":"mcp_nope","enabled":true}""");
        Assert.Equal((int)RpcErrorCode.RegistryItemNotFound, missing!.Error!.Code);
    }

    [Fact]
    public async Task Добавление_ЧерезРоутер_ПопадаетВКонфиг()
    {
        using var mcp = new McpTestSetup();
        var setup = new ResourcesTestSetup();
        var router = SupervisorMethods.CreateRouter(setup.Sessions.Manager, setup.Accounts, setup.HarnessMethods, setup.Detector.Detector, null, null, null, mcp: mcp.Methods);
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var added = await router.CallAsync(2, Methods.McpAdd, """{"name":"ctx","spec":{"transport":"stdio","command":"npx","args":["-y","x"],"env":{"K":"sk-live-0123456789"}}}""");
        Assert.Null(added!.Error);
        var info = added.Result(ProtocolJson.Wire.McpServerInfo);
        Assert.Equal(("ctx", "sk-…6789", McpSource.Manual), (info.Name, info.Env!["K"], info.Source));
        Assert.Equal(Path.Combine(mcp.Root, "mcp", "config.json"), mcp.Block.ConfigPathIfEnabled());
        Assert.Contains("\"K\":\"sk-live-0123456789\"", mcp.ConfigJson);
    }
}
