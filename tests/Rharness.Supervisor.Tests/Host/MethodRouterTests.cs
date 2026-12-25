using System.Text.Json.Nodes;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>Роутер: машина состояний handshake (до initialize, версия, идемпотентность, лог clientInfo), неизвестный метод, уведомления, конверт.</summary>
public class MethodRouterTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public async Task ДоИнициализации_ЛюбойМетод_Ошибка32000()
    {
        var router = SupervisorMethods.CreateRouter();
        var response = await router.HandleAsync(HostTest.Decode("""{"jsonrpc":"2.0","id":5,"method":"session/list"}"""), Ct);
        Assert.Equal(5, response!.Id);
        Assert.Equal((int)RpcErrorCode.NotInitialized, response.Error!.Code);
        Assert.Equal(HandshakeState.NotInitialized, router.State);
    }

    [Fact]
    public async Task Initialize_РукопожатиеИзSupervisorInfo()
    {
        var router = SupervisorMethods.CreateRouter();
        var response = await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);
        Assert.Equal(HandshakeState.Initialized, router.State);
        Assert.Equal(1, response!.Id);
        var result = response.Result(ProtocolJson.Wire.InitializeResult);
        Assert.Equal(ProtocolInfo.Version, result.ProtocolVersion);
        Assert.Equal(SupervisorInfo.Version, result.SupervisorVersion);
        Assert.Equal("json", result.Encoding);
        Assert.Equal(SupervisorInfo.Capabilities, result.Capabilities);
    }

    [Fact]
    public async Task ПовторныйInitialize_ТотЖеОтвет()
    {
        var router = SupervisorMethods.CreateRouter();
        var first = await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);
        var second = await router.HandleAsync(HostTest.Decode(HostTest.Initialize.Replace("\"id\":1", "\"id\":2")), Ct);
        Assert.Equal(2, second!.Id);
        Assert.Equal(first!.Result!.Value.GetRawText(), second.Result!.Value.GetRawText());
        Assert.Equal(HandshakeState.Initialized, router.State);
    }

    [Fact]
    public async Task НесовпадениеВерсии_32001_Терминально()
    {
        var router = SupervisorMethods.CreateRouter();
        var response = await router.HandleAsync(HostTest.Decode("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2"}}"""), Ct);
        Assert.Equal(HandshakeState.VersionMismatch, router.State);
        Assert.Equal((int)RpcErrorCode.ProtocolVersionMismatch, response!.Error!.Code);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"supported":["1"]}"""), JsonNode.Parse(response.Error.Data!.Value.GetRawText())));
    }

    [Fact]
    public async Task InitializeБезВерсии_32602_КаналОткрыт()
    {
        var router = SupervisorMethods.CreateRouter();
        var response = await router.HandleAsync(HostTest.Decode("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}"""), Ct);
        Assert.Equal((int)RpcErrorCode.InvalidParams, response!.Error!.Code);
        Assert.Contains("protocolVersion", response.Error.Data!.Value.GetRawText());
        Assert.Equal(HandshakeState.NotInitialized, router.State);

        // ошибочный initialize не закрывает канал: корректный проходит
        Assert.NotNull((await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct))!.Result);
    }

    [Fact]
    public async Task Initialize_СообщаетClientInfoВЛог()
    {
        var clients = new List<string?>();
        var router = SupervisorMethods.CreateRouter(client => clients.Add(client?.Name));
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);
        await router.HandleAsync(HostTest.Decode("""{"jsonrpc":"2.0","id":2,"method":"initialize","params":{"protocolVersion":"1"}}"""), Ct);
        Assert.Equal(["rharness", null], clients);
    }

    [Fact]
    public async Task НеизвестныйМетод_32601_СИменемВData()
    {
        var router = SupervisorMethods.CreateRouter();
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);
        var response = await router.HandleAsync(HostTest.Decode("""{"jsonrpc":"2.0","id":7,"method":"foo/bar"}"""), Ct);
        Assert.Equal(7, response!.Id);
        Assert.Equal((int)RpcErrorCode.MethodNotFound, response.Error!.Code);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"method":"foo/bar"}"""), JsonNode.Parse(response.Error.Data!.Value.GetRawText())));
    }

    [Fact]
    public async Task Уведомление_НикогдаБезОтвета()
    {
        var router = SupervisorMethods.CreateRouter();
        Assert.Null(await router.HandleAsync(HostTest.Decode("""{"jsonrpc":"2.0","method":"session/list"}"""), Ct));
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);
        Assert.Null(await router.HandleAsync(HostTest.Decode("""{"jsonrpc":"2.0","method":"foo/bar"}"""), Ct));
        Assert.Null(await router.HandleAsync(HostTest.Decode("""{"jsonrpc":"2.0","method":"session/start","params":{"harness":"claude"}}"""), Ct));
    }

    [Fact]
    public async Task НетJsonrpc_32600()
    {
        var router = SupervisorMethods.CreateRouter();
        var response = await router.HandleAsync(HostTest.Decode("""{"id":3,"method":"initialize"}"""), Ct);
        Assert.Equal(3, response!.Id);
        Assert.Equal((int)RpcErrorCode.InvalidRequest, response.Error!.Code);
    }
}
