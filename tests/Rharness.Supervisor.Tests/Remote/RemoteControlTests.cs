using System.Net;
using System.Net.Sockets;
using Rharness.Protocol;
using Rharness.Supervisor.Remote;
using Rharness.Supervisor.Tests.Host;

namespace Rharness.Supervisor.Tests.Remote;

/// <summary>
/// R0.10a: <c>remote/*</c> через реестр — статус выключенного, включение (токен 43 символа в URL-фрагменте, TTL по умолчанию
/// 240 мин от фейкового времени), повторное включение — новый токен и тот же порт, порт занят → -32602 inUse, диапазоны,
/// revoke всех (новый токен) и по чужому id, TTL истёк → сам disable, disable идемпотентен и без хвостов.
/// </summary>
public class RemoteControlTests
{
    [Fact]
    public async Task Выключен_Статус_ИDisableИдемпотентен()
    {
        await using var setup = await new RemoteTestSetup().InitializedAsync();
        var status = await setup.StatusAsync();
        Assert.False(status.Enabled);
        Assert.Equal(0, status.ConnectedClients);
        Assert.Null(status.Token);
        Assert.Equal(new EmptyResult(), await setup.DisableAsync());
    }

    [Fact]
    public async Task Enable_ТокенВUrl_TtlПоУмолчанию_СтатусСовпадает()
    {
        await using var setup = await new RemoteTestSetup().InitializedAsync();
        var enabled = await setup.EnableAsync();
        Assert.Equal(43, enabled.Token.Length);
        Assert.Equal($"http://127.0.0.1:{enabled.Port}/#{enabled.Token}", enabled.Url);
        Assert.Equal("127.0.0.1", enabled.BindAddress);
        Assert.Equal(setup.Time.Now.UtcDateTime.AddMinutes(RemoteControl.DefaultTtlMinutes), enabled.ExpiresAt);
        Assert.All(enabled.Addresses, a => Assert.EndsWith($":{enabled.Port}/#{enabled.Token}", a.Url));

        var status = await setup.StatusAsync();
        Assert.True(status.Enabled);
        Assert.Equal(RemoteTransport.Lan, status.Transport);
        Assert.Equal((enabled.Token, enabled.Port, enabled.ExpiresAt, 0), (status.Token, status.Port, status.ExpiresAt, status.ConnectedClients));

        Assert.Equal(new EmptyResult(), await setup.DisableAsync());
        Assert.False((await setup.StatusAsync()).Enabled);
        await setup.Sessions.WaitUntilAsync(() => setup.Time.LiveTimers == 0, RemoteTestSetup.Ct); // таймер TTL снят
    }

    [Fact]
    public async Task ПовторноеВключение_НовыйТокен_ТотЖеПорт_Ttl0_БезИстечения()
    {
        await using var setup = await new RemoteTestSetup().InitializedAsync();
        var first = await setup.EnableAsync();
        var second = await setup.EnableAsync(ttlForever: true);
        Assert.Equal(first.Port, second.Port);
        Assert.NotEqual(first.Token, second.Token);
        Assert.Null(second.ExpiresAt);
        Assert.Equal(second.Token, (await setup.StatusAsync()).Token);
    }

    [Theory]
    [InlineData("""{"port":70000}""", "port")]
    [InlineData("""{"port":0}""", "port")]
    [InlineData("""{"ttlMinutes":-1}""", "ttlMinutes")]
    [InlineData("""{"ttlMinutes":10081}""", "ttlMinutes")]
    public async Task Диапазоны_НеверноЗаданы_InvalidParams(string parms, string field)
    {
        await using var setup = await new RemoteTestSetup().InitializedAsync();
        var response = (await setup.CallRawAsync(5, Methods.RemoteEnable, parms))!;
        Assert.Equal((int)RpcErrorCode.InvalidParams, response.Error!.Code);
        Assert.Equal(("outOfRange", field), (response.Error.Data!.Value.GetProperty("reason").GetString(), response.Error.Data.Value.GetProperty("field").GetString()));
        Assert.False((await setup.StatusAsync()).Enabled);
    }

    [Fact]
    public async Task ПортЗанят_InUse_СерверНеПоднялся()
    {
        await using var setup = await new RemoteTestSetup().InitializedAsync();
        var blocker = new TcpListener(IPAddress.Loopback, 0);
        blocker.Start();
        var port = ((IPEndPoint)blocker.LocalEndpoint).Port;
        try
        {
            var response = (await setup.CallRawAsync(5, Methods.RemoteEnable, $$"""{"port":{{port}}}"""))!;
            Assert.Equal((int)RpcErrorCode.InvalidParams, response.Error!.Code);
            Assert.Equal("inUse", response.Error.Data!.Value.GetProperty("reason").GetString());
            Assert.False((await setup.StatusAsync()).Enabled);
        }
        finally
        {
            blocker.Stop();
        }
    }

    [Fact]
    public async Task RevokeВсех_НовыйТокен_НастройкиИПортПрежние_RevokeЧужойId_NotFound()
    {
        await using var setup = await new RemoteTestSetup().InitializedAsync();
        var first = await setup.EnableAsync(allowStart: true);
        var revoked = await setup.CallRawAsync(5, Methods.RemoteRevoke, "{}");
        Assert.Equal(new EmptyResult(), HostTest.Result<EmptyResult>(revoked!, ProtocolJson.Wire.EmptyResult));
        var status = await setup.StatusAsync();
        Assert.NotEqual(first.Token, status.Token);
        Assert.Equal((first.Port, true), (status.Port, status.AllowStart));

        var unknown = (await setup.CallRawAsync(6, Methods.RemoteRevoke, """{"clientId":"c_nope"}"""))!;
        Assert.Equal((int)RpcErrorCode.InvalidParams, unknown.Error!.Code);
        Assert.Equal("clientId", unknown.Error.Data!.Value.GetProperty("field").GetString());

        Assert.Equal(new EmptyResult(), await setup.DisableAsync());
        Assert.Equal(new EmptyResult(), HostTest.Result<EmptyResult>((await setup.CallRawAsync(7, Methods.RemoteRevoke, "{}"))!, ProtocolJson.Wire.EmptyResult)); // выключен — {}
    }

    [Fact]
    public async Task TtlИстёк_СамDisable()
    {
        await using var setup = await new RemoteTestSetup().InitializedAsync();
        var enabled = await setup.EnableAsync();
        setup.Time.Advance(TimeSpan.FromMinutes(RemoteControl.DefaultTtlMinutes - 1));
        Assert.True((await setup.StatusAsync()).Enabled);
        setup.Time.Advance(TimeSpan.FromMinutes(2));
        await setup.Sessions.WaitUntilAsync(() => !setup.Remote.Status().Enabled, RemoteTestSetup.Ct);
        Assert.Equal(setup.Time.Now.UtcDateTime.AddMinutes(-1), enabled.ExpiresAt); // 239 + 2 минуты: истёк минуту назад
        await setup.Sessions.WaitUntilAsync(() => setup.Time.LiveTimers == 0, RemoteTestSetup.Ct);
    }
}
