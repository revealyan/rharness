using System.Net.Http;
using System.Net.Sockets;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Tests.Harnesses;

/// <summary>Установщик: порядок шагов и прогресса, команда npm (Claude Code и Codex — один рецепт), ошибки сети и npm, идемпотентность.</summary>
public class HarnessInstallerTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task Install_ИдётПоШагамИДокладываетПрогрессПоПорядку()
    {
        var setup = new HarnessTestSetup();
        var progress = new RecordingProgress();

        var result = await setup.Installer.InstallAsync(setup.Claude, progress, None);

        Assert.Equal(
            [InstallStep.DownloadRuntime, InstallStep.UnpackRuntime, InstallStep.InstallPackage, InstallStep.Ready],
            progress.Steps.Distinct());
        Assert.Equal(progress.Steps.Order(), progress.Steps);
        Assert.True(progress.Reports.Zip(progress.Reports.Skip(1), (a, b) => a.Percent <= b.Percent).All(x => x));
        Assert.Equal(100, progress.Reports[^1].Percent);
        Assert.Contains("Claude Code 2.1.354 установлен", progress.Reports[^1].Message);

        var directory = Path.Combine(HarnessTestSetup.Root, "harnesses", "claude", "2.1.354");
        var request = Assert.Single(setup.Runner.Requests);
        Assert.Equal(setup.Runtime.NodeExecutable, request.FileName);
        Assert.Equal(
            [setup.Runtime.NpmCliPath, "install", "--prefix", directory, "@anthropic-ai/claude-code@2.1.354"],
            request.Arguments);
        Assert.Equal(directory, request.WorkingDirectory);
        Assert.Equal(TimeSpan.FromMinutes(10), request.Timeout);
        Assert.Equal("1", request.EnvironmentVariables["DISABLE_AUTOUPDATER"]);
        Assert.Equal("1", request.EnvironmentVariables["DISABLE_TELEMETRY"]);
        Assert.Equal("false", request.EnvironmentVariables["npm_config_update_notifier"]);

        Assert.True(setup.Versions.IsInstalled("claude", "2.1.354"));
        Assert.Equal("2.1.354", setup.Versions.GetCurrent("claude"));
        Assert.Equal(
            (directory, Path.Combine(directory, @"node_modules\.bin\claude.cmd"), setup.Runtime.NodeExecutable),
            (result.Paths.InstallDirectory, result.Paths.EntryPoint, result.Paths.NodeExecutable));
        Assert.False(result.AlreadyInstalled);
    }

    [Fact]
    public async Task Install_Codex_ТотЖеПуть_NpmСтавитПакетOpenAiCodex()
    {
        var setup = new HarnessTestSetup();
        var progress = new RecordingProgress();

        var result = await setup.Installer.InstallAsync(setup.Codex, progress, None);

        var directory = Path.Combine(HarnessTestSetup.Root, "harnesses", "codex", "0.180.0");
        var request = Assert.Single(setup.Runner.Requests);
        Assert.Equal(setup.Runtime.NodeExecutable, request.FileName);
        Assert.Equal(
            [setup.Runtime.NpmCliPath, "install", "--prefix", directory, "@openai/codex@0.180.0"],
            request.Arguments);
        Assert.Contains("Codex 0.180.0 установлен", progress.Reports[^1].Message);
        Assert.True(setup.Versions.IsInstalled("codex", "0.180.0"));
        Assert.Equal("0.180.0", setup.Versions.GetCurrent("codex"));
        Assert.Null(setup.Versions.GetCurrent("claude")); // сосед не задет
        Assert.Equal(
            (directory, Path.Combine(directory, @"node_modules\.bin\codex.cmd"), setup.Runtime.NodeExecutable),
            (result.Paths.InstallDirectory, result.Paths.EntryPoint, result.Paths.NodeExecutable));
    }

    [Fact]
    public async Task Install_ОшибкаСети_ПричинаИХвостВСообщении()
    {
        var handler = FakeHttpMessageHandler.Throwing(
            new HttpRequestException("Нет связи с nodejs.org", new SocketException((int)SocketError.HostUnreachable)));
        var setup = new HarnessTestSetup(handler);

        var ex = await Assert.ThrowsAsync<HarnessInstallException>(() => setup.Installer.InstallAsync(setup.Claude, new RecordingProgress(), None));

        Assert.Equal("claude", ex.Harness);
        Assert.Contains("Не удалось скачать Node", ex.Message);
        Assert.Contains("Нет связи с nodejs.org", ex.Message);
        Assert.Contains("Подробности:", ex.Message);
        Assert.NotNull(ex.OutputTail);
        Assert.Contains(ex.OutputTail, ex.Message);
        Assert.Empty(setup.Runner.Requests);
    }

    [Fact]
    public async Task Install_NpmЗавершилсяСОшибкой_КодИХвостВывода()
    {
        var setup = new HarnessTestSetup();
        var progress = new RecordingProgress();
        var head = string.Concat(Enumerable.Repeat("npm warn deprecated\n", 300));
        setup.Runner.FailWith(1, head + "npm ERR! code E404\nnpm ERR! 404 Not Found");

        var ex = await Assert.ThrowsAsync<HarnessInstallException>(() => setup.Installer.InstallAsync(setup.Claude, progress, None));

        Assert.Equal("npm install завершился с кодом 1.", ex.Reason);
        Assert.NotNull(ex.OutputTail);
        Assert.True(ex.OutputTail.Length <= HarnessInstallException.TailLength);
        Assert.DoesNotContain(head, ex.OutputTail);
        Assert.EndsWith("npm ERR! 404 Not Found", ex.OutputTail);
        Assert.Contains(ex.OutputTail, ex.Message);
        Assert.DoesNotContain(InstallStep.Ready, progress.Steps);
        Assert.False(setup.Versions.IsInstalled("claude", "2.1.354"));
        Assert.Null(setup.Versions.GetCurrent("claude"));
    }

    [Fact]
    public async Task Install_NpmЗатянул_ПричинаТаймаут()
    {
        var setup = new HarnessTestSetup();
        setup.Runner.OnRun = _ => Task.FromResult(new ProcessResult(-1, string.Empty, string.Empty, TimedOut: true));

        var ex = await Assert.ThrowsAsync<HarnessInstallException>(() => setup.Installer.InstallAsync(setup.Claude, new RecordingProgress(), None));

        Assert.Equal("npm install не завершился за 10 мин и был остановлен.", ex.Reason);
    }

    [Fact]
    public async Task Install_NpmПрошёлНоТочкиВходаНет_Ошибка()
    {
        var setup = new HarnessTestSetup();
        setup.Runner.OnRun = _ => Task.FromResult(new ProcessResult(0, string.Empty, string.Empty));

        var ex = await Assert.ThrowsAsync<HarnessInstallException>(() => setup.Installer.InstallAsync(setup.Claude, new RecordingProgress(), None));

        Assert.Contains("точка входа не найдена", ex.Message);
        Assert.Contains("claude.cmd", ex.Message);
        Assert.False(setup.Versions.IsInstalled("claude", "2.1.354"));
    }

    [Fact]
    public async Task Install_УжеУстановлен_ТолькоГотово()
    {
        var setup = new HarnessTestSetup();
        await setup.Installer.InstallAsync(setup.Claude, new RecordingProgress(), None);
        var progress = new RecordingProgress();

        var result = await setup.Installer.InstallAsync(setup.Claude, progress, None);

        Assert.Equal([InstallStep.Ready], progress.Steps);
        Assert.Contains("уже установлен", progress.Reports[0].Message);
        Assert.Single(setup.Runner.Requests);
        Assert.True(result.AlreadyInstalled);
        Assert.Equal("2.1.354", setup.Versions.GetCurrent("claude"));
    }

    [Fact]
    public async Task Install_ОборваннаяУстановка_КаталогПересоздаётся()
    {
        var setup = new HarnessTestSetup();
        var directory = setup.Versions.InstallDirectory("claude", "2.1.354");
        var stale = Path.Combine(directory, "node_modules", "old.txt");
        setup.FileSystem.CreateDirectory(directory);
        setup.FileSystem.WriteAllText(stale, "остаток прошлой попытки");

        await setup.Installer.InstallAsync(setup.Claude, new RecordingProgress(), None);

        Assert.False(setup.FileSystem.FileExists(stale));
        Assert.True(setup.Versions.IsInstalled("claude", "2.1.354"));
    }
}
