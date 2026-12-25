using System.Net.Http;
using System.Net.Sockets;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Tests.Harnesses;

/// <summary>Приватный Node: скачивание, контрольная сумма, распаковка, маркер «уже установлено». Сеть — фейк.</summary>
public class HarnessRuntimeTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task EnsureInstalled_СкачиваетПроверяетИРаспаковывает()
    {
        var setup = new HarnessTestSetup();
        var progress = new RecordingProgress();
        var runtime = setup.Runtime;
        var zipPath = runtime.InstallDirectory + ".zip";
        Assert.False(runtime.IsInstalled());

        await runtime.EnsureInstalledAsync(progress, None);

        Assert.Equal([TestRelease(setup).DownloadUrl], setup.Http.RequestedUrls);
        Assert.False(setup.FileSystem.FileExists(zipPath));
        Assert.True(setup.FileSystem.FileExists(runtime.NodeExecutable));
        Assert.Equal(
            HarnessTestSetup.NodeZipSha256,
            setup.FileSystem.ReadAllText(Path.Combine(runtime.InstallDirectory, HarnessRuntime.MarkerFileName)));
        Assert.True(runtime.IsInstalled());
        Assert.Equal(
            (zipPath, runtime.InstallDirectory, TestRelease(setup).ArchiveRoot),
            Assert.Single(setup.FileSystem.Extractions));

        var download = progress.Reports.Where(r => r.Step == InstallStep.DownloadRuntime).ToArray();
        Assert.Equal(0, download[0].Percent);
        Assert.Equal(HarnessTestSetup.NodeZipBytes.Length, download[0].TotalBytes);
        Assert.Equal(HarnessTestSetup.NodeZipBytes.Length, download[^1].ReceivedBytes);
        Assert.InRange(download[^1].Percent, 1, 40);
        Assert.Equal(InstallStep.UnpackRuntime, progress.Steps[^1]);
        Assert.Equal(45, progress.Reports[^1].Percent);
    }

    [Fact]
    public async Task EnsureInstalled_УжеУстановлен_НеКачаетПовторно()
    {
        var setup = new HarnessTestSetup();
        await setup.Runtime.EnsureInstalledAsync(new RecordingProgress(), None);

        var progress = new RecordingProgress();
        await setup.Runtime.EnsureInstalledAsync(progress, None);

        Assert.Single(setup.Http.RequestedUrls);
        Assert.Empty(progress.Reports);
    }

    [Fact]
    public async Task EnsureInstalled_ДругаяСуммаВМаркере_Пересоздаёт()
    {
        var setup = new HarnessTestSetup();
        await setup.Runtime.EnsureInstalledAsync(new RecordingProgress(), None);
        var marker = Path.Combine(setup.Runtime.InstallDirectory, HarnessRuntime.MarkerFileName);
        setup.FileSystem.WriteAllText(marker, new string('0', 64));
        Assert.False(setup.Runtime.IsInstalled());

        await setup.Runtime.EnsureInstalledAsync(new RecordingProgress(), None);

        Assert.Equal(2, setup.Http.RequestedUrls.Count);
        Assert.Equal(HarnessTestSetup.NodeZipSha256, setup.FileSystem.ReadAllText(marker));
        Assert.True(setup.Runtime.IsInstalled());
    }

    [Fact]
    public async Task EnsureInstalled_НесовпалаСумма_ОшибкаБезМаркера()
    {
        var setup = new HarnessTestSetup(release: new NodeRelease("v99.0.0", new string('0', 64)));

        var ex = await Assert.ThrowsAsync<HarnessInstallException>(() => setup.Runtime.EnsureInstalledAsync(new RecordingProgress(), None));

        Assert.Contains("Контрольная сумма", ex.Message);
        Assert.Contains(HarnessTestSetup.NodeZipSha256, ex.Message);
        Assert.False(setup.Runtime.IsInstalled());
        Assert.False(setup.FileSystem.FileExists(setup.Runtime.InstallDirectory + ".zip"));
        Assert.Empty(setup.FileSystem.Extractions);
    }

    [Fact]
    public async Task EnsureInstalled_ОшибкаСети_ПричинаИПодробности()
    {
        var handler = FakeHttpMessageHandler.Throwing(
            new HttpRequestException("Ошибка при отправке запроса", new SocketException((int)SocketError.HostUnreachable)));
        var setup = new HarnessTestSetup(handler);

        var ex = await Assert.ThrowsAsync<HarnessInstallException>(() => setup.Runtime.EnsureInstalledAsync(new RecordingProgress(), None));

        Assert.Equal(HarnessRuntime.RuntimeName, ex.Harness);
        Assert.StartsWith("Не удалось скачать Node v99.0.0 с nodejs.org: Ошибка при отправке запроса.", ex.Reason);
        Assert.Contains("прокси", ex.Reason);
        Assert.NotNull(ex.OutputTail);
        Assert.Contains("Подробности:", ex.Message);
        Assert.Contains(ex.OutputTail, ex.Message);
        Assert.Empty(setup.FileSystem.Extractions);
        Assert.False(setup.FileSystem.FileExists(setup.Runtime.InstallDirectory + ".zip"));
    }

    private static NodeRelease TestRelease(HarnessTestSetup setup) => setup.Runtime.Release;
}
