using Rharness.Supervisor.Env;
using Rharness.Supervisor.Tests.Accounts;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Env;

/// <summary>Поиск в PATH: расширения .exe/.cmd/.bat, sh-скрипт без расширения не берётся, порядок каталогов как у where.</summary>
public class PathToolLocatorTests
{
    private const string Bin = @"C:\tools\bin";

    private const string Sys = @"C:\Windows\system32";

    private static PathToolLocator Locator(FakeEnvironmentProvider environment, TestFileSystem fileSystem, params string[] directories)
    {
        environment.Values["PATH"] = string.Join(Path.PathSeparator, directories);
        return new PathToolLocator(environment, fileSystem);
    }

    [Fact]
    public void Find_СкриптБезРасширенияПропускается_БерётсяExe()
    {
        var environment = new FakeEnvironmentProvider();
        var fileSystem = new TestFileSystem();
        fileSystem.WriteAllText(Path.Combine(Bin, "docker"), "#!/bin/sh");
        fileSystem.WriteAllText(Path.Combine(Bin, "docker.exe"), "exe");
        var locator = Locator(environment, fileSystem, Bin);

        Assert.Equal(Path.Combine(Bin, "docker.exe"), locator.Find("docker"));
    }

    [Theory]
    [InlineData("git.exe", "git")]
    [InlineData("npm.cmd", "npm")]
    [InlineData("thing.bat", "thing")]
    public void Find_СРасширением_Найдено(string fileName, string name)
    {
        var environment = new FakeEnvironmentProvider();
        var fileSystem = new TestFileSystem();
        fileSystem.WriteAllText(Path.Combine(Bin, fileName), "x");
        var locator = Locator(environment, fileSystem, Bin);

        Assert.Equal(Path.Combine(Bin, fileName), locator.Find(name));
    }

    [Fact]
    public void Find_ТолькоБезРасширения_Null()
    {
        var environment = new FakeEnvironmentProvider();
        var fileSystem = new TestFileSystem();
        fileSystem.WriteAllText(Path.Combine(Bin, "git"), "#!/bin/sh");
        var locator = Locator(environment, fileSystem, Bin);

        Assert.Null(locator.Find("git"));
    }

    [Fact]
    public void Find_ИмяУжеСРасширением()
    {
        var environment = new FakeEnvironmentProvider();
        var fileSystem = new TestFileSystem();
        fileSystem.WriteAllText(Path.Combine(Bin, "pwsh.exe"), "x");
        var locator = Locator(environment, fileSystem, Bin);

        Assert.Equal(Path.Combine(Bin, "pwsh.exe"), locator.Find("pwsh.exe"));
        Assert.Equal(Path.Combine(Bin, "pwsh.exe"), locator.Find("pwsh"));
    }

    [Fact]
    public void Find_ПервыйКаталогВыигрывает_PathБезПеременныхNull()
    {
        var environment = new FakeEnvironmentProvider();
        var fileSystem = new TestFileSystem();
        fileSystem.WriteAllText(Path.Combine(Bin, "git.cmd"), "cmd");
        fileSystem.WriteAllText(Path.Combine(Sys, "git.exe"), "exe");
        var locator = Locator(environment, fileSystem, Sys, Bin);

        Assert.Equal(Path.Combine(Sys, "git.exe"), locator.Find("git"));
        Assert.Null(Locator(environment, fileSystem, "").Find("git"));
    }
}
