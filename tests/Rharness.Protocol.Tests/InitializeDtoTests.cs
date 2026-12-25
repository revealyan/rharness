using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>Handshake initialize — примеры раздела 2 docs/protocol.md.</summary>
public class InitializeDtoTests
{
    [Fact]
    public void InitializeParams_КруговойПроход() =>
        Json.RoundtripIsEquivalent("""{"protocolVersion":"1","clientInfo":{"name":"rharness","version":"0.1.0"}}""", ProtocolJson.Wire.InitializeParams);

    [Fact]
    public void ClientInfo_КруговойПроход() =>
        Json.RoundtripIsEquivalent("""{"name":"rharness","version":"0.1.0"}""", ProtocolJson.Wire.ClientInfo);

    [Fact]
    public void InitializeResult_КруговойПроход() =>
        Json.RoundtripIsEquivalent(
            """{"protocolVersion":"1","supervisorVersion":"0.1.0","encoding":"json","capabilities":["harnesses.install","accounts.login","env.detect","approval.interactive"]}""",
            ProtocolJson.Wire.InitializeResult);

    [Fact]
    public void ВерсияПротокола_Единица()
    {
        Assert.Equal("1", ProtocolInfo.Version);
        var result = JsonSerializer.Deserialize("""{"protocolVersion":"1","supervisorVersion":"0.1.0","encoding":"json","capabilities":[]}""", ProtocolJson.Wire.InitializeResult)!;
        Assert.Equal(ProtocolInfo.Version, result.ProtocolVersion);
        Assert.Empty(result.Capabilities);
    }
}
