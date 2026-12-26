using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>
/// R0.10a: DTO Remote control — имена методов, транспорт и вид адреса строками (<c>lan</c>, <c>tailscale</c>),
/// необязательные поля не пишутся (port, ttlMinutes, expiresAt, url/token у выключенного статуса), bool пишется всегда,
/// handshake читает <c>clientInfo</c>, roundtrip через контекст канала.
/// </summary>
public class RemoteDtoTests
{
    [Fact]
    public void ИменаМетодов_КакВСпецификации()
    {
        Assert.Equal("remote/status", Methods.RemoteStatus);
        Assert.Equal("remote/enable", Methods.RemoteEnable);
        Assert.Equal("remote/disable", Methods.RemoteDisable);
        Assert.Equal("remote/revoke", Methods.RemoteRevoke);
        Assert.Equal("remote/handshake", Methods.RemoteHandshake);
        Assert.Equal(-32050, (int)RpcErrorCode.RemoteUnauthorized);
    }

    [Fact]
    public void Enable_Params_НеЗаданныеПоляНеПишутся_BoolВсегда()
    {
        Json.RoundtripIsEquivalent("""{"bindToLan":false,"allowStart":false}""", ProtocolJson.Wire.RemoteEnableParams);
        Json.RoundtripIsEquivalent("""{"port":8787,"bindToLan":true,"ttlMinutes":0,"allowStart":true}""", ProtocolJson.Wire.RemoteEnableParams);

        var parms = JsonSerializer.Deserialize("""{"bindToLan":true}""", ProtocolJson.Wire.RemoteEnableParams)!;
        Assert.Equal(((int?)null, true, (int?)null, false), (parms.Port, parms.BindToLan, parms.TtlMinutes, parms.AllowStart));
    }

    [Fact]
    public void Enable_Result_АдресаМашины_ВидСтрокой_ВремяСМиллисекундами()
    {
        const string result =
            """{"url":"http://192.168.1.10:8787/#tok_123","token":"tok_123","expiresAt":"2026-12-26T16:00:00.000Z","port":8787,"bindAddress":"0.0.0.0","allowStart":false,"addresses":[{"ip":"192.168.1.10","kind":"lan","url":"http://192.168.1.10:8787/#tok_123"},{"ip":"100.64.1.2","kind":"tailscale","url":"http://100.64.1.2:8787/#tok_123"}]}""";
        Json.RoundtripIsEquivalent(result, ProtocolJson.Wire.RemoteEnableResult);
        var parsed = JsonSerializer.Deserialize(result, ProtocolJson.Wire.RemoteEnableResult)!;
        Assert.Equal((RemoteAddressKind.Tailscale, "100.64.1.2"), (parsed.Addresses[1].Kind, parsed.Addresses[1].Ip));

        // без TTL поле expiresAt отсутствует целиком
        Json.RoundtripIsEquivalent(
            """{"url":"http://127.0.0.1:8787/#t","token":"t","port":8787,"bindAddress":"127.0.0.1","allowStart":false,"addresses":[]}""",
            ProtocolJson.Wire.RemoteEnableResult);
    }

    [Fact]
    public void Status_Выключен_ТолькоФлаг_Включён_ВсеПоля()
    {
        var off = JsonSerializer.Deserialize("""{"enabled":false,"connectedClients":0}""", ProtocolJson.Wire.RemoteStatusResult)!;
        Assert.Equal((false, 0, (string?)null, (int?)null, (RemoteTransport?)null), (off.Enabled, off.ConnectedClients, off.Token, off.Port, off.Transport));
        Assert.Equal("""{"enabled":false,"connectedClients":0,"allowStart":false}""", JsonSerializer.Serialize(off, ProtocolJson.Wire.RemoteStatusResult));

        Json.RoundtripIsEquivalent(
            """{"enabled":true,"transport":"lan","url":"http://127.0.0.1:8787/#t","token":"t","connectedClients":2,"port":8787,"bindAddress":"127.0.0.1","expiresAt":"2026-12-26T16:00:00.000Z","allowStart":true,"addresses":[{"ip":"127.0.0.1","kind":"lan","url":"http://127.0.0.1:8787/#t"}]}""",
            ProtocolJson.Wire.RemoteStatusResult);
    }

    [Fact]
    public void Revoke_Handshake_Ping_Roundtrip()
    {
        Json.RoundtripIsEquivalent("""{"clientId":"c_abc"}""", ProtocolJson.Wire.RemoteRevokeParams);
        Json.RoundtripIsEquivalent("""{}""", ProtocolJson.Wire.RemoteRevokeParams);

        Json.RoundtripIsEquivalent(
            """{"token":"tok_123","clientInfo":{"name":"phone","version":"1"}}""",
            ProtocolJson.Wire.RemoteHandshakeParams);
        Json.RoundtripIsEquivalent(
            """{"clientId":"c_abc","protocolVersion":"1","supervisorVersion":"0.2.0","allowStart":false}""",
            ProtocolJson.Wire.RemoteHandshakeResult);
        Json.RoundtripIsEquivalent("""{"serverTime":"2026-12-26T12:00:00.123Z"}""", ProtocolJson.Wire.RemotePingResult);
    }
}
