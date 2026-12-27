using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Tests.Harnesses;

/// <summary>Локатор собирает полные пути claude.cmd / codex.cmd и node.exe по каталогу установки.</summary>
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
        Assert.Equal("claude", paths.Harness);
        Assert.Equal("2.1.354", paths.Version);
        Assert.Equal(Path.Combine(Root, "harnesses", "claude", "2.1.354"), paths.InstallDirectory);
        Assert.Equal(
            Path.Combine(Root, "harnesses", "claude", "2.1.354", "node_modules", ".bin", "claude.cmd"),
            paths.EntryPoint);
        Assert.Equal(Path.Combine(Root, "runtime", "node", setup.Runtime.Release.Version, "node.exe"), paths.NodeExecutable);
    }

    [Fact]
    public void Locate_Codex_ПутиСвоейВерсииИТочкойВхода()
    {
        setup.InstallCodexVersion("0.180.0");

        var paths = setup.Locator.Locate(HarnessCatalog.Codex);

        Assert.NotNull(paths);
        Assert.Equal("codex", paths.Harness);
        Assert.Equal(Path.Combine(Root, "harnesses", "codex", "0.180.0"), paths.InstallDirectory);
        Assert.Equal(Path.Combine(Root, "harnesses", "codex", "0.180.0", "node_modules", ".bin", "codex.cmd"), paths.EntryPoint);
        Assert.Equal(setup.Runtime.NodeExecutable, paths.NodeExecutable); // тот же приватный Node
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
        Assert.Equal(Path.Combine(Root, "harnesses", "claude", "2.1.300"), older.InstallDirectory);
        Assert.Equal(setup.Runtime.NodeExecutable, older.NodeExecutable);
        Assert.Equal("2.1.354", current?.Version);
    }
}
