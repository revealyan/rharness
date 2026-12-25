using System.ComponentModel;
using Rharness.Supervisor.Env;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Tests.Accounts;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Env;

/// <summary>Детектор на фейках: PATH — словарь, файлы — память, процессы — заглушка с выводом версий. Реальные процессы не запускаются.</summary>
public class EnvironmentDetectorTests
{
    private const string Bin = @"C:\tools\bin";

    private const string Sys = @"C:\Windows\system32";

    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task DetectAsync_ВсеНайдено_ВерсииИзВыводаКоманд()
    {
        var setup = new DetectorSetup(Bin);
        setup.AddTool(Bin, "git.exe", "git version 2.53.0.windows.1");
        setup.AddTool(Bin, "docker.exe", "Docker version 29.2.1, build a5c7197");
        setup.AddTool(Bin, "podman.exe", "podman version 5.2.3");
        setup.AddTool(Bin, "node.exe", "v24.19.0");
        setup.AddTool(Bin, "npm.cmd", "11.17.0");
        setup.AddTool(Bin, "python.exe", "Python 3.12.10");
        setup.AddTool(Bin, "uv.exe", "uv 0.12.7 (61291a8ca)");
        setup.AddTool(Bin, "dotnet.exe", "10.0.303");
        setup.AddTool(Bin, "gh.exe", "gh version 2.101.0 (2026-09-15)");
        setup.AddTool(Bin, "rg.exe", "ripgrep 14.1.0");
        setup.AddTool(Bin, "bash.exe", "GNU bash, version 5.2.37(1)-release");
        setup.AddTool(Bin, "pwsh.exe", "7.7.1");
        setup.AddTool(Bin, "powershell.exe", "5.1.26100.10248");
        setup.AddTool(Bin, "wsl.exe", "d\0o\0c\0k\0e\0r\0-\0d\0e\0s\0k\0t\0o\0p\0\r\0\n\0");

        var tools = await setup.Detector.DetectAsync(None);

        Assert.Equal(14, tools.Count);
        Assert.All(tools, tool => Assert.True(tool.Found, tool.Name));
        Assert.All(tools, tool => Assert.StartsWith(Bin + Path.DirectorySeparatorChar, tool.Path));
        Assert.All(tools, tool => Assert.False(string.IsNullOrEmpty(tool.Purpose)));
        var byName = tools.ToDictionary(tool => tool.Name);
        Assert.Equal("2.53.0.windows.1", byName["git"].Version);
        Assert.Equal("24.19.0", byName["node"].Version);
        Assert.Equal("11.17.0", byName["npm"].Version);
        Assert.Equal("docker-desktop", byName["wsl"].Version);
        Assert.Equal("winget install Git.Git", byName["git"].InstallHint);
        Assert.Equal(14, setup.Runner.Requests.Count);
        Assert.All(setup.Runner.Requests, request => Assert.Equal(TimeSpan.FromSeconds(3), request.Timeout));
        Assert.Equal(Path.Combine(Bin, "npm.cmd"), byName["npm"].Path);
    }

    [Fact]
    public async Task DetectAsync_КомандыВерсий_ИзКаталога()
    {
        var setup = new DetectorSetup(Bin);
        setup.AddTool(Bin, "pwsh.exe", "7.7.1");
        setup.AddTool(Bin, "powershell.exe", "5.1.26100.10248");
        setup.AddTool(Bin, "wsl.exe", "docker-desktop");
        setup.AddTool(Bin, "git.exe", "git version 2.53.0");

        await setup.Detector.DetectAsync(None);

        Assert.Equal(["-NoProfile", "-Command", "$PSVersionTable.PSVersion.ToString()"], setup.RequestFor("pwsh").Arguments);
        Assert.Equal(["--list", "--quiet"], setup.RequestFor("wsl").Arguments);
        Assert.Equal(["--version"], setup.RequestFor("git").Arguments);
        Assert.Equal(Bin, setup.RequestFor("git").WorkingDirectory);
        Assert.Empty(setup.RequestFor("git").EnvironmentVariables);
    }

    [Fact]
    public async Task DetectAsync_Ничего_ПроцессыНеЗапускаются()
    {
        var setup = new DetectorSetup(Bin);

        var tools = await setup.Detector.DetectAsync(None);

        Assert.Equal(ToolCatalog.All.Select(tool => tool.Name), tools.Select(tool => tool.Name));
        Assert.All(tools, tool =>
        {
            Assert.False(tool.Found);
            Assert.Null(tool.Version);
            Assert.Null(tool.Path);
            Assert.False(string.IsNullOrEmpty(tool.Purpose));
        });
        Assert.Equal("winget install Git.Git", Assert.Single(tools, tool => tool.Name == "git").InstallHint);
        Assert.Equal("wsl --install", Assert.Single(tools, tool => tool.Name == "wsl").InstallHint);
        Assert.Null(Assert.Single(tools, tool => tool.Name == "powershell").InstallHint);
        Assert.Empty(setup.Runner.Requests);
    }

    [Fact]
    public async Task DetectAsync_Частично_РасширенияИПорядокКаталогов()
    {
        var setup = new DetectorSetup(Bin, Sys);
        setup.AddTool(Sys, "git.exe", "git version 2.53.0");          // только во втором каталоге
        setup.AddTool(Bin, "npm.cmd", "11.17.0");                     // cmd-обёртка
        setup.AddTool(Sys, "node.exe", "v24.19.0");
        setup.AddTool(Bin, "node.exe", "v22.0.0");                    // первый каталог выигрывает — как where

        var tools = await setup.Detector.DetectAsync(None);
        var byName = tools.ToDictionary(tool => tool.Name);

        Assert.Equal(Path.Combine(Sys, "git.exe"), byName["git"].Path);
        Assert.Equal("2.53.0", byName["git"].Version);
        Assert.Equal(Path.Combine(Bin, "npm.cmd"), byName["npm"].Path);
        Assert.Equal("22.0.0", byName["node"].Version);
        Assert.False(byName["docker"].Found);
        Assert.Equal(["git", "node", "npm"], tools.Where(tool => tool.Found).Select(tool => tool.Name));
        Assert.Equal(3, setup.Runner.Requests.Count);
    }

    [Fact]
    public async Task DetectAsync_ВерсияЗависла_ТаймаутНеВешаетОстальных()
    {
        var setup = new DetectorSetup(Bin);
        setup.AddTool(Bin, "docker.exe", "never printed");
        setup.AddTool(Bin, "git.exe", "git version 2.53.0");
        setup.Runner.OnRun = request => request.FileName.EndsWith("docker.exe", StringComparison.OrdinalIgnoreCase)
            ? Task.FromResult(new ProcessResult(-1, string.Empty, string.Empty, TimedOut: true))
            : setup.DefaultRun(request);

        var tools = await setup.Detector.DetectAsync(None);
        var byName = tools.ToDictionary(tool => tool.Name);

        Assert.True(byName["docker"].Found);
        Assert.Null(byName["docker"].Version);
        Assert.Equal("2.53.0", byName["git"].Version);
    }

    [Fact]
    public async Task DetectAsync_КомандаСОшибкой_НайденБезВерсии()
    {
        var setup = new DetectorSetup(Bin);
        setup.AddTool(Bin, "python.exe", "Python was not found; run without arguments to install from the Microsoft Store", exitCode: 9009);

        var python = Assert.Single(await setup.Detector.DetectAsync(None), tool => tool.Name == "python");

        Assert.True(python.Found);
        Assert.Null(python.Version);
    }

    [Fact]
    public async Task DetectAsync_ФайлНеЗапускается_НайденБезВерсии_ОстальныеНеПострадали()
    {
        var setup = new DetectorSetup(Bin);
        setup.AddTool(Bin, "docker.exe", "never printed");
        setup.AddTool(Bin, "git.exe", "git version 2.53.0");
        setup.Runner.OnRun = request => request.FileName.EndsWith("docker.exe", StringComparison.OrdinalIgnoreCase)
            ? throw new Win32Exception(193, "not a valid application")
            : setup.DefaultRun(request);

        var tools = await setup.Detector.DetectAsync(None);
        var byName = tools.ToDictionary(tool => tool.Name);

        Assert.True(byName["docker"].Found);
        Assert.Null(byName["docker"].Version);
        Assert.Equal("2.53.0", byName["git"].Version);
    }

    [Fact]
    public async Task DetectAsync_ПустыеЗаписиPath_Пропускаются()
    {
        var setup = new DetectorSetup("", Bin, "");
        setup.AddTool(Bin, "git.exe", "git version 2.53.0");

        var tools = await setup.Detector.DetectAsync(None);

        Assert.True(Assert.Single(tools, tool => tool.Name == "git").Found);
    }

    private sealed class DetectorSetup
    {
        public FakeEnvironmentProvider Environment { get; } = new();

        public TestFileSystem FileSystem { get; } = new();

        public FakeProcessRunner Runner { get; } = new();

        public EnvironmentDetector Detector { get; }

        private readonly Dictionary<string, (string Output, int ExitCode)> outputs = new(StringComparer.OrdinalIgnoreCase);

        public DetectorSetup(params string[] pathDirectories)
        {
            Environment.Values["PATH"] = string.Join(Path.PathSeparator, pathDirectories);
            Detector = new EnvironmentDetector(Environment, FileSystem, Runner);
            Runner.OnRun = DefaultRun;
        }

        public ProcessRequest RequestFor(string name) => Runner.Requests.Single(request => Path.GetFileNameWithoutExtension(request.FileName).Equals(name, StringComparison.OrdinalIgnoreCase));

        public Task<ProcessResult> DefaultRun(ProcessRequest request) =>
            outputs.TryGetValue(Path.GetFileNameWithoutExtension(request.FileName), out var output)
                ? Task.FromResult(new ProcessResult(output.ExitCode, output.Output, string.Empty))
                : Task.FromResult(new ProcessResult(0, string.Empty, string.Empty));

        /// <summary>«Исполняемый файл» в каталоге + что печатает его команда версии.</summary>
        public void AddTool(string directory, string fileName, string versionOutput, int exitCode = 0)
        {
            FileSystem.WriteAllText(Path.Combine(directory, fileName), "fake");
            outputs[Path.GetFileNameWithoutExtension(fileName)] = (versionOutput, exitCode);
        }
    }
}
