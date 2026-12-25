using Rharness.Protocol;
using Rharness.Supervisor.Env;
using Rharness.Supervisor.Tests.Env;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>env/detect на фейках: все инструменты каталога (14) по порядку с «что даёт»; найденный — версия и путь, ненайденный — подсказка.</summary>
public class EnvDetectTests
{
    [Fact]
    public async Task Detect_ЧетырнадцатьИнструментовКаталога_ПустойPATH()
    {
        var router = await new ResourcesTestSetup().InitializedRouterAsync();

        var response = await router.CallAsync(2, Methods.EnvDetect);

        Assert.Null(response!.Error);
        var tools = response.Result(ProtocolJson.Wire.EnvDetectResult).Tools;
        Assert.Equal(14, tools.Length);
        Assert.Equal(ToolCatalog.All.Select(t => t.Name), tools.Select(t => t.Name));
        Assert.Equal(ToolCatalog.All.Select(t => t.Purpose), tools.Select(t => t.Purpose));
        Assert.All(tools, t => Assert.False(t.Found));
        Assert.All(tools, t => Assert.Null(t.Version));
        Assert.All(tools, t => Assert.Null(t.Path));
        Assert.Equal("winget install Git.Git", tools.First(t => t.Name == "git").InstallHint);
        Assert.Null(tools.First(t => t.Name == "powershell").InstallHint);
    }

    [Fact]
    public async Task Detect_НайденныйИнструмент_ВерсияИПуть()
    {
        var detector = new DetectorSetup(@"C:\tools\git\bin");
        detector.AddTool(@"C:\tools\git\bin", "git.exe", "git version 2.53.0.windows.1\n");
        var setup = new ResourcesTestSetup(detector: detector);
        var router = await setup.InitializedRouterAsync();

        var response = await router.CallAsync(2, Methods.EnvDetect);

        var tools = response!.Result(ProtocolJson.Wire.EnvDetectResult).Tools;
        Assert.Equal(14, tools.Length);
        var git = tools.First(t => t.Name == "git");
        Assert.Equal((true, "2.53.0.windows.1", @"C:\tools\git\bin\git.exe"), (git.Found, git.Version, git.Path));
        Assert.False(tools.First(t => t.Name == "docker").Found);
    }
}
