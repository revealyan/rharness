using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>R0.10a: <c>remote/*</c> — методы и params на проводе (defaults, полный набор, revoke по id и всех), result читается в DTO; порт занят — RpcException -32602.</summary>
public class RemoteApiTests
{
    private const string Enabled =
        """{"enabled":true,"transport":"lan","url":"http://192.168.1.10:7171/#tok_43chars","token":"tok_43chars","connectedClients":2,"port":7171,"bindAddress":"0.0.0.0","expiresAt":"2026-12-27T02:40:00.000Z","allowStart":true,"addresses":[{"ip":"192.168.1.10","kind":"lan","url":"http://192.168.1.10:7171/#tok_43chars"},{"ip":"100.64.0.5","kind":"tailscale","url":"http://100.64.0.5:7171/#tok_43chars"}],"clients":[{"clientId":"c_a","name":"rharness-web","connectedAt":"2026-12-27T00:00:00.000Z"},{"clientId":"c_b","name":"rharness-web","connectedAt":"2026-12-27T00:01:00.000Z"}]}""";

    private static T Params<T>(RpcMessage request, JsonTypeInfo<T> typeInfo) =>
        JsonSerializer.Deserialize(ClientTest.Params(request), typeInfo)!;

    [Fact]
    public async Task Remote_Статус_Включение_Выключение_Отзыв()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.RemoteStatus, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(Enabled)));
            s.On(Methods.RemoteEnable, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                """{"url":"http://127.0.0.1:7171/#tok_43chars","token":"tok_43chars","expiresAt":"2026-12-27T02:40:00.000Z","port":7171,"bindAddress":"127.0.0.1","allowStart":false,"addresses":[]}""")));
            s.On(Methods.RemoteDisable, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
            s.On(Methods.RemoteRevoke, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
        });
        var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);
        await using var _ = client;

        var status = await client.Remote.StatusAsync(ClientTest.Ct);
        Assert.True(ClientTest.SameJson(ClientTest.Element("{}"), ClientTest.Params(supervisor.Request(Methods.RemoteStatus))));
        Assert.Equal((true, RemoteTransport.Lan, 2, true), (status.Enabled, status.Transport, status.ConnectedClients, status.AllowStart));
        Assert.Equal("http://192.168.1.10:7171/#tok_43chars", status.Url);
        Assert.Equal("tok_43chars", status.Token);
        Assert.Equal(new DateTime(2026, 12, 27, 2, 40, 0, DateTimeKind.Utc), status.ExpiresAt);
        Assert.Equal([RemoteAddressKind.Lan, RemoteAddressKind.Tailscale], status.Addresses!.Select(a => a.Kind).ToArray());
        // R0.10b: подключённые списком — id для revoke; фасад доступен Presentation через интерфейс
        Assert.Equal(["c_a", "c_b"], status.Clients!.Select(client => client.ClientId).ToArray());
        Assert.Equal(new DateTime(2026, 12, 27, 0, 1, 0, DateTimeKind.Utc), status.Clients![1].ConnectedAt);
        Assert.Same(client.Remote, Assert.IsAssignableFrom<IRemoteApi>(client.Remote));

        // defaults: только явные false/значения — port и ttlMinutes (null) на проводе нет
        var enabled = await client.Remote.EnableAsync(ct: ClientTest.Ct);
        Assert.True(ClientTest.SameJson(ClientTest.Element("""{"bindToLan":false,"allowStart":false}"""), ClientTest.Params(supervisor.Request(Methods.RemoteEnable))));
        Assert.Equal((7171, "127.0.0.1", false, "tok_43chars"), (enabled.Port, enabled.BindAddress, enabled.AllowStart, enabled.Token));
        Assert.Empty(enabled.Addresses);

        var full = new RemoteEnableParams(7171, BindToLan: true, TtlMinutes: 0, AllowStart: true);
        await client.Remote.EnableAsync(7171, true, 0, true, ClientTest.Ct);
        var parms = Params(supervisor.Requests.Where(r => r.Method == Methods.RemoteEnable).Last(), ProtocolJson.Wire.RemoteEnableParams);
        Assert.Equal(full, parms);

        await client.Remote.DisableAsync(ClientTest.Ct);
        Assert.True(ClientTest.SameJson(ClientTest.Element("{}"), ClientTest.Params(supervisor.Request(Methods.RemoteDisable))));

        await client.Remote.RevokeAsync("c_1", ClientTest.Ct);
        Assert.Equal("c_1", Params(supervisor.Request(Methods.RemoteRevoke), ProtocolJson.Wire.RemoteRevokeParams).ClientId);
        await client.Remote.RevokeAsync(ct: ClientTest.Ct);
        Assert.True(ClientTest.SameJson(ClientTest.Element("{}"), ClientTest.Params(supervisor.Requests.Where(r => r.Method == Methods.RemoteRevoke).Last())));
    }

    [Fact]
    public async Task Remote_Выключен_ПортЗанят_НеПоддерживается()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.RemoteStatus, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element("""{"enabled":false,"connectedClients":0}""")));
            s.On(Methods.RemoteEnable, r => RpcMessage.Failure(r.Id!.Value, new RpcError((int)RpcErrorCode.InvalidParams, "invalid params", ClientTest.Element("""{"field":"port","reason":"inUse"}"""))));
            s.On(Methods.RemoteRevoke, r => RpcMessage.Failure(r.Id!.Value, new RpcError((int)RpcErrorCode.NotSupported, "not supported", ClientTest.Element("""{"feature":"remote"}"""))));
        });
        var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);
        await using var _ = client;

        var off = await client.Remote.StatusAsync(ClientTest.Ct);
        Assert.Equal((false, 0, (string?)null), (off.Enabled, off.ConnectedClients, off.Token));
        Assert.Null(off.Transport);
        Assert.Null(off.Addresses);

        var inUse = await Assert.ThrowsAsync<RpcException>(() => client.Remote.EnableAsync(7171, ct: ClientTest.Ct));
        Assert.Equal((int)RpcErrorCode.InvalidParams, inUse.Code);
        Assert.Equal("inUse", inUse.Details!.Value.GetProperty("reason").GetString());

        var notSupported = await Assert.ThrowsAsync<RpcException>(() => client.Remote.RevokeAsync(ct: ClientTest.Ct));
        Assert.True(notSupported.Is(RpcErrorCode.NotSupported));
    }
}
