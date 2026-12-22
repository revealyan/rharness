using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

public class ProbeTests
{
    [Fact]
    public void Probe()
    {
        var json = JsonSerializer.Serialize(new SessionStartParams("claude", "C:\\work\\app", "claude:oauth", null, PermissionMode.AcceptEdits, "Привет"), ProtocolJson.Wire.SessionStartParams);
        Assert.Contains("acceptEdits", json);
        Assert.Contains("Привет", json);
        Assert.DoesNotContain("model", json);

        const string line = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"1","clientInfo":{"name":"rharness","version":"0.1.0"}}}""" + "\r\n";
        var message = RpcFraming.Decode(line)!;
        var again = RpcFraming.Encode(message);
        Assert.Equal(line.Replace("\r", ""), again);
        var parms = JsonSerializer.Deserialize(message.Params!.Value, ProtocolJson.Wire.InitializeParams)!;
        Assert.Equal("rharness", parms.ClientInfo.Name);

        var ev = (TextDeltaEvent)JsonSerializer.Deserialize("""{"kind":"textDelta","sessionId":"s","seq":1,"at":"2026-12-21T14:00:00.123Z","text":"Привет"}""", ProtocolJson.Wire.SessionEvent)!;
        Assert.Equal("Привет", ev.Text);
        var evJson = JsonSerializer.Serialize(ev, ProtocolJson.Wire.SessionEvent);
        Assert.Equal(1, CountOccurrences(evJson, "\"kind\""));
        Assert.Contains("2026-12-21T14:00:00.123Z", evJson);
    }

    private static int CountOccurrences(string text, string sub)
    {
        var count = 0;
        for (var i = text.IndexOf(sub, StringComparison.Ordinal); i >= 0; i = text.IndexOf(sub, i + 1, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
