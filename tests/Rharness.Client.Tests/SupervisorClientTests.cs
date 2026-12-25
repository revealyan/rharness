using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>Фасад на фиктивном супервизоре: handshake, несовпадение версии, фильтр событий по сессии, проброс NOT_SUPPORTED.</summary>
public class SupervisorClientTests
{
    [Fact]
    public async Task ConnectAsync_ШлётInitializeСВерсиейИClientInfo_ХранитОтвет()
    {
        await using var supervisor = new FakeSupervisor();
        await using var client = new SupervisorClient(supervisor.Transport, new ClientInfo("rharness", "0.1.0"));

        var hello = await client.ConnectAsync(ClientTest.Ct);

        var parms = JsonSerializer.Deserialize(ClientTest.Params(supervisor.Request(Methods.Initialize)), ProtocolJson.Wire.InitializeParams)!;
        Assert.Equal(ProtocolInfo.Version, parms.ProtocolVersion);
        Assert.Equal(new ClientInfo("rharness", "0.1.0"), parms.ClientInfo);
        Assert.Equal("1", hello.ProtocolVersion);
        Assert.Equal("0.1.0", hello.SupervisorVersion);
        Assert.Equal("json", hello.Encoding);
        Assert.Contains("approval.interactive", hello.Capabilities);
        Assert.Same(hello, client.Supervisor);
    }

    [Fact]
    public async Task НесовпадениеВерсии_ПонятноеИсключение_КаналЗакрыт()
    {
        var mismatch = new RpcError((int)RpcErrorCode.ProtocolVersionMismatch, "Protocol version mismatch", ClientTest.Element("""{"supported":["2"]}"""));
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.Initialize, r => RpcMessage.Failure(r.Id, mismatch)));
        await using var client = new SupervisorClient(supervisor.Transport);

        var error = await Assert.ThrowsAsync<ProtocolVersionMismatchException>(() => client.ConnectAsync(ClientTest.Ct));

        Assert.Equal(["2"], error.Supported);
        Assert.Contains("поддерживает 2", error.Message);
        Assert.Contains("оболочка — 1", error.Message);
        Assert.True(error.Is(RpcErrorCode.ProtocolVersionMismatch));
        Assert.True(supervisor.Transport.IsClosed); // потомка не оставляем
        Assert.Null(client.Supervisor);
    }

    [Fact]
    public async Task SubscribeSessionEvents_ФильтруетПоСессии_ОтпискаРаботает()
    {
        await using var supervisor = new FakeSupervisor();
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);
        var all = new List<SessionEvent>();
        var mine = new List<SessionEvent>();
        client.SessionEventReceived += all.Add;
        using var subscription = client.SubscribeSessionEvents("s_1", mine.Add);

        supervisor.Notify("session/event", """{"kind":"textDelta","sessionId":"s_1","seq":1,"at":"2026-12-21T14:00:00.123Z","text":"моя"}""");
        supervisor.Notify("session/event", """{"kind":"textDelta","sessionId":"s_2","seq":1,"at":"2026-12-21T14:00:00.124Z","text":"чужая"}""");
        await ClientTest.BarrierAsync(client);
        Assert.Equal(2, all.Count);
        Assert.Equal("моя", Assert.IsType<TextDeltaEvent>(Assert.Single(mine)).Text);

        subscription.Dispose();
        supervisor.Notify("session/event", """{"kind":"textDelta","sessionId":"s_1","seq":2,"at":"2026-12-21T14:00:00.125Z","text":"ещё"}""");
        await ClientTest.BarrierAsync(client);
        Assert.Equal(3, all.Count);
        Assert.Single(mine);
    }

    [Fact]
    public async Task МетодNotSupported_ПробрасываетсяКакRpcException()
    {
        var notSupported = new RpcError((int)RpcErrorCode.NotSupported, "Not supported", ClientTest.Element("""{"feature":"accounts/detect"}"""));
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.AccountsDetect, r => RpcMessage.Failure(r.Id, notSupported)));
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var error = await Assert.ThrowsAsync<RpcException>(() => client.Accounts.DetectAsync("claude", ClientTest.Ct));

        Assert.True(error.Is(RpcErrorCode.NotSupported));
        Assert.Equal("accounts/detect", error.Details!.Value.GetProperty("feature").GetString());
    }

    [Fact]
    public async Task СобытияФасада_ТрансляцияСКанала()
    {
        await using var supervisor = new FakeSupervisor();
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);
        ApprovalRequestParams? asked = null;
        RpcMessage? unknown = null;
        client.ApprovalRequested += p => asked = p;
        client.UnknownNotification += m => unknown = m;

        supervisor.Transport.Send("""{"jsonrpc":"2.0","id":5,"method":"approval/request","params":{"approvalId":"a_9","sessionId":"s_1","tool":"Edit","input":{"file_path":"a.cs"},"description":"Изменить файл","timeoutMs":1000}}""");
        supervisor.Notify("something/new", """{"n":1}""");
        await ClientTest.BarrierAsync(client);

        Assert.Equal("a_9", asked?.ApprovalId);
        Assert.Equal("something/new", unknown?.Method);
    }
}
