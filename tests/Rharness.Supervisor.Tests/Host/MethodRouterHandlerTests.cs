using System.Text.Json;
using System.Text.Json.Nodes;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>Конвейер обработчиков роутера: типизированная регистрация (params → DTO → result) и маппинг исключений на коды раздела 6.</summary>
public class MethodRouterHandlerTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public async Task ТипизированныйОбработчик_ParamsВDto_ResultВJson()
    {
        var router = new MethodRouter(SupervisorInfo.Handshake());
        router.Register<SessionSendMessageParams, SessionStartResult>(
            Methods.SessionSendMessage,
            (parms, _) => Task.FromResult(new SessionStartResult("s_1", "m", parms.Text, PermissionMode.Default, ["thinking"])));
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var send = new SessionSendMessageParams("s_7f3a", "C:\\work\\app");
        var parms = JsonSerializer.SerializeToElement(send, ProtocolJson.Wire.SessionSendMessageParams);
        var response = await router.HandleAsync(RpcMessage.Request(4, Methods.SessionSendMessage, parms), Ct);

        Assert.Equal(4, response!.Id);
        Assert.Equal("C:\\work\\app", response.Result(ProtocolJson.Wire.SessionStartResult).Cwd);
    }

    [Fact]
    public async Task ОбработчикБросилRpcException_ЕгоКодИData()
    {
        var router = new MethodRouter(SupervisorInfo.Handshake());
        router.Register<EmptyResult, EmptyResult>(Methods.SessionList, _ => throw new RpcException(
            RpcErrorCode.HarnessNotInstalled, "harness not installed", HostErrors.Data(new JsonObject { ["harness"] = "codex" })));
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var response = await router.HandleAsync(RpcMessage.Request(2, Methods.SessionList, RpcMessage.EmptyObject), Ct);
        Assert.Equal((int)RpcErrorCode.HarnessNotInstalled, response!.Error!.Code);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"harness":"codex"}"""), JsonNode.Parse(response.Error.Data!.Value.GetRawText())));
    }

    [Fact]
    public async Task НеверныйТипПоляВParams_32602()
    {
        var router = new MethodRouter(SupervisorInfo.Handshake());
        router.Register<AccountsDetectParams, AccountsResult>(Methods.AccountsDetect, _ => new AccountsResult([]));
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var response = await router.HandleAsync(RpcMessage.Request(2, Methods.AccountsDetect, HostTest.Element("""{"harness":5}""")), Ct);
        Assert.Equal((int)RpcErrorCode.InvalidParams, response!.Error!.Code);
        Assert.Contains("\"field\":\"harness\"", response.Error.Data!.Value.GetRawText());
    }

    [Fact]
    public async Task ОбработчикБросилДругое_32603_СДеталью()
    {
        var router = new MethodRouter(SupervisorInfo.Handshake());
        router.Register<EmptyResult, EmptyResult>(Methods.SessionList, _ => throw new InvalidOperationException("boom"));
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var response = await router.HandleAsync(RpcMessage.Request(2, Methods.SessionList, RpcMessage.EmptyObject), Ct);
        Assert.Equal((int)RpcErrorCode.InternalServerError, response!.Error!.Code);
        Assert.Contains("boom", response.Error.Data!.Value.GetRawText());
    }

    [Fact]
    public void ПовторнаяРегистрация_Ошибка()
    {
        var router = new MethodRouter(SupervisorInfo.Handshake());
        router.RegisterNotSupported(Methods.SessionList);
        Assert.Throws<InvalidOperationException>(() => router.RegisterNotSupported(Methods.SessionList));
    }
}
