using System.ComponentModel;
using Rharness.Supervisor.Env;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Tests.Env;

/// <summary>Детектор: команда версии с ошибкой / файл не запускается / пустые записи PATH — вкладка не падает, остальные инструменты обрабатываются.</summary>
public class EnvironmentDetectorFailureTests
{
    private const string Bin = @"C:\tools\bin";

    private static readonly CancellationToken None = CancellationToken.None;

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
}
