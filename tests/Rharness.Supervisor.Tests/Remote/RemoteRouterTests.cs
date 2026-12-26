using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Remote;
using Rharness.Supervisor.Tests.Host;

namespace Rharness.Supervisor.Tests.Remote;

/// <summary>
/// R0.10a: ограниченный роутер удалённого подключения — разрешённые методы идут в общий роутер (с его ошибками), всё
/// прочее — METHOD_NOT_FOUND; <c>session/start</c> — только при allowStart; <c>ping</c> — здесь; уведомление без ответа.
/// </summary>
public class RemoteRouterTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("accounts/create")]
    [InlineData("accounts/list")]
    [InlineData("harnesses/install")]
    [InlineData("session/close")]
    [InlineData("session/rename")]
    [InlineData("session/command")]
    [InlineData("process/watch")]
    [InlineData("storage/clear")]
    [InlineData("supervisor/shutdown")]
    [InlineData("mcp/add")]
    [InlineData("remote/enable")]
    [InlineData("remote/handshake")]
    [InlineData("initialize")]
    [InlineData("no/such")]
    public async Task Запрещённые_MethodNotFound_СИменемМетода(string method)
    {
        var router = new RemoteRouter(await new ResourcesTestSetup().InitializedRouterAsync(), () => false);
        var response = await router.HandleAsync(RpcMessage.Request(7, method, HostTest.Element("""{"confirm":true}""")), Ct);
        Assert.Equal((long?)7, response!.Id);
        Assert.Equal((int)RpcErrorCode.MethodNotFound, response.Error!.Code);
        Assert.Equal(method, response.Error.Data!.Value.GetProperty("method").GetString());
    }

    [Fact]
    public async Task Разрешённые_ИдутВОбщийРоутер_СЕгоОшибками()
    {
        var router = new RemoteRouter(await new ResourcesTestSetup().InitializedRouterAsync(), () => false);
        foreach (var method in RemoteRouter.Allowed.Where(m => m != RemoteRouter.Ping))
        {
            Assert.True(router.IsAllowed(method), method);
        }

        var list = await router.HandleAsync(RpcMessage.Request(1, Methods.SessionList, RpcMessage.EmptyObject), Ct);
        Assert.Equal(JsonValueKind.Array, list!.Result!.Value.GetProperty("sessions").ValueKind);

        var status = await router.HandleAsync(RpcMessage.Request(2, Methods.SupervisorStatus, RpcMessage.EmptyObject), Ct);
        Assert.Equal("child", status!.Result!.Value.GetProperty("mode").GetString());

        var missing = await router.HandleAsync(RpcMessage.Request(3, Methods.SessionHistory, RpcMessage.EmptyObject), Ct);
        Assert.Equal((int)RpcErrorCode.InvalidParams, missing!.Error!.Code); // sessionId — как у оболочки

        var respond = await router.HandleAsync(RpcMessage.Request(4, Methods.ApprovalRespond, RpcMessage.EmptyObject), Ct);
        Assert.Equal((int)RpcErrorCode.InvalidParams, respond!.Error!.Code); // decision обязателен — проверка общего роутера

        var unknownSession = await router.HandleAsync(RpcMessage.Request(5, Methods.SessionTasks, HostTest.Element("""{"sessionId":"nope"}""")), Ct);
        Assert.Equal((int)RpcErrorCode.SessionNotFound, unknownSession!.Error!.Code);
    }

    [Fact]
    public async Task SessionStart_ТолькоПриAllowStart_ИначеКакНеСуществует()
    {
        var inner = await new ResourcesTestSetup().InitializedRouterAsync();
        var denied = new RemoteRouter(inner, () => false);
        var response = await denied.HandleAsync(RpcMessage.Request(1, Methods.SessionStart, RpcMessage.EmptyObject), Ct);
        Assert.Equal((int)RpcErrorCode.MethodNotFound, response!.Error!.Code);
        Assert.False(denied.IsAllowed(Methods.SessionStart));

        var allowed = new RemoteRouter(inner, () => true);
        var delegated = await allowed.HandleAsync(RpcMessage.Request(2, Methods.SessionStart, RpcMessage.EmptyObject), Ct);
        Assert.Equal((int)RpcErrorCode.InvalidParams, delegated!.Error!.Code); // общий роутер проверил harness — значит, дошёл
        Assert.Equal("harness", delegated.Error.Data!.Value.GetProperty("field").GetString());
    }

    [Fact]
    public async Task Ping_Здесь_УведомлениеБезОтвета()
    {
        var router = new RemoteRouter(await new ResourcesTestSetup().InitializedRouterAsync(), () => false);
        var pong = await router.HandleAsync(RpcMessage.Request(9, RemoteRouter.Ping, RpcMessage.EmptyObject), Ct);
        var result = pong!.Result!.Value.Deserialize(ProtocolJson.Wire.RemotePingResult)!;
        Assert.Equal((long?)9, pong.Id);
        Assert.True(result.ServerTime > DateTime.UtcNow.AddMinutes(-1));

        Assert.Null(await router.HandleAsync(RpcMessage.Notification("no/such"), Ct));
        Assert.Null(await router.HandleAsync(RpcMessage.Notification(Methods.SessionList), Ct));
    }
}
