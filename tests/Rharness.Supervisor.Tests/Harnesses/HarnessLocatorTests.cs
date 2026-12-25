using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Tests.Harnesses;

/// <summary>Локатор собирает полные пути claude.cmd и node.exe по каталогу установки.</summary>
public class HarnessLocatorTests
{
    private const string Root = HarnessTestSetup.Root;

    private readonly HarnessTestSetup setup = new();

    [Fact]
    public void Locate_ПоТекущейВерсии_ПолныеПути()
    {
        setup.InstallClaudeVersion("2.1.354");

        var paths = setup.Locator.Locate(setup.Claude);

        Assert.NotNull(paths);
        Assert.Equal("claude-code", paths.Harness);
        Assert.Equal("2.1.354", paths.Version);
        Assert.Equal(Path.Combine(Root, "harnesses", "claude-code", "2.1.354"), paths.InstallDirectory);
        Assert.Equal(
            Path.Combine(Root, "harnesses", "claude-code", "2.1.354", "node_modules", ".bin", "claude.cmd"),
            paths.EntryPoint);
        Assert.Equal(Path.Combine(Root, "runtime", "node", setup.Runtime.Release.Version, "node.exe"), paths.NodeExecutable);
    }

    [Fact]
    public void Locate_НетCurrent_Null()
    {
        Assert.Null(setup.Locator.Locate(setup.Claude));
    }

    [Fact]
    public void Locate_ПоВерсии_НеЗависитОтCurrent()
    {
        setup.InstallClaudeVersion("2.1.354");

        var older = setup.Locator.Locate(setup.Claude, "2.1.300");
        var current = setup.Locator.Locate(setup.Claude);

        Assert.Equal("2.1.300", older.Version);
        Assert.Equal(Path.Combine(Root, "harnesses", "claude-code", "2.1.300"), older.InstallDirectory);
        Assert.Equal(setup.Runtime.NodeExecutable, older.NodeExecutable);
        Assert.Equal("2.1.354", current?.Version);
    }
}
