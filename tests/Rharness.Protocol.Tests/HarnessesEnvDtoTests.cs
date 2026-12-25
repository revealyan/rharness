using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>harnesses/* и env/detect — формы раздела 3 docs/protocol.md.</summary>
public class HarnessesEnvDtoTests
{
    [Fact]
    public void Harnesses_КруговойПроход()
    {
        Json.RoundtripIsEquivalent("""{"harnesses":[{"name":"claude","title":"Claude Code","version":"2.1.229","sizeBytes":104857600}]}""", ProtocolJson.Wire.HarnessesCatalogResult);
        Json.RoundtripIsEquivalent("""{"harness":"claude"}""", ProtocolJson.Wire.HarnessesInstallParams);
        Json.RoundtripIsEquivalent(
            """{"harness":{"name":"claude","state":"installed","installedVersion":"2.1.229","path":"C:\\Users\\me\\AppData\\Local\\rharness\\harnesses\\claude\\2.1.229","capabilities":["thinking","usage","fileEdit","command","approval","interrupt"]}}""",
            ProtocolJson.Wire.HarnessesInstallResult);
    }

    [Fact]
    public void HarnessStatus_ТриСостояния()
    {
        Json.RoundtripIsEquivalent("""{"name":"claude","state":"notInstalled","capabilities":[]}""", ProtocolJson.Wire.HarnessStatus);
        Json.RoundtripIsEquivalent("""{"name":"claude","state":"installedOutdated","installedVersion":"2.0.1","capabilities":[]}""", ProtocolJson.Wire.HarnessStatus);

        var status = JsonSerializer.Deserialize("""{"name":"claude","state":"installed","installedVersion":"2.1.229","path":"C:\\x","capabilities":["interrupt"]}""", ProtocolJson.Wire.HarnessStatus)!;
        Assert.Equal(HarnessState.Installed, status.State);
        Assert.Equal("2.1.229", status.InstalledVersion);
        Assert.Equal(["interrupt"], status.Capabilities);
    }

    [Fact]
    public void HarnessesStatusResult_КруговойПроход() =>
        Json.RoundtripIsEquivalent("""{"harnesses":[{"name":"claude","state":"notInstalled","capabilities":[]}]}""", ProtocolJson.Wire.HarnessesStatusResult);

    [Fact]
    public void InstallProgressNotification_КруговойПроход()
    {
        Json.RoundtripIsEquivalent("""{"harness":"claude","phase":"download","receivedBytes":1024,"totalBytes":2048}""", ProtocolJson.Wire.InstallProgressNotification);
        Json.RoundtripIsEquivalent("""{"harness":"claude","phase":"verify"}""", ProtocolJson.Wire.InstallProgressNotification);
        Json.RoundtripIsEquivalent("""{"harness":"claude","phase":"unpack"}""", ProtocolJson.Wire.InstallProgressNotification);
        Json.RoundtripIsEquivalent("""{"harness":"claude","phase":"runtime","message":"ставлю приватный Node 24"}""", ProtocolJson.Wire.InstallProgressNotification);
    }

    [Fact]
    public void EnvDetect_КруговойПроход() =>
        Json.RoundtripIsEquivalent(
            """{"tools":[{"name":"git","found":true,"version":"2.53.0","path":"C:\\Program Files\\Git\\cmd\\git.exe","purpose":"история и worktree"},{"name":"docker","found":false,"purpose":"контейнеры","installHint":"winget install Docker.DockerDesktop"},{"name":"uv","found":false,"purpose":"изолированные окружения Python"}]}""",
            ProtocolJson.Wire.EnvDetectResult);
}
