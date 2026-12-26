using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>
/// Запуск установленного харнеса: node + cli.js (старая раскладка пакета); нативный exe по <c>package.json</c> «bin», когда
/// cli.js в пакете нет (Claude Code 2.1.3xx: <c>bin/claude.exe</c>); ничего нет на диске — как раньше (каталоги тестов виртуальные);
/// «bin» за пределами пакета не запускаем.
/// </summary>
public sealed class HarnessLaunchTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "rharness-launch-" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // занято чем-то другим — временный каталог, переживёт
        }
    }

    [Fact]
    public void CliJs_present_runs_private_node_with_it()
    {
        var paths = Setup("cli.js", "console.log(1)");
        var launch = HarnessLaunch.ForPaths(paths, HarnessCatalog.ClaudeCode);
        Assert.Equal((paths.NodeExecutable, Path.GetDirectoryName(paths.NodeExecutable)), (launch.ExePath, launch.PathDirectory));
        Assert.Equal([HarnessLaunch.CliJs(paths, HarnessCatalog.ClaudeCode)], launch.Arguments);
    }

    [Fact]
    public void Native_exe_in_package_bin_runs_directly_when_no_cli_js()
    {
        var paths = Setup("bin/claude.exe", "MZ");
        Write("package.json", """{"name":"@anthropic-ai/claude-code","bin":{"claude":"bin/claude.exe"}}""");
        File.Delete(HarnessLaunch.CliJs(paths, HarnessCatalog.ClaudeCode));
        Assert.Equal(Path.Combine(PackageDirectory(paths), "bin", "claude.exe"), HarnessLaunch.NativeExecutable(paths, HarnessCatalog.ClaudeCode));
        var launch = HarnessLaunch.ForPaths(paths, HarnessCatalog.ClaudeCode);
        Assert.Equal(Path.Combine(PackageDirectory(paths), "bin", "claude.exe"), launch.ExePath);
        Assert.Empty(launch.Arguments);
        Assert.Equal(Path.GetDirectoryName(paths.NodeExecutable), launch.PathDirectory); // node — в PATH для хуков и MCP
    }

    [Fact]
    public void Nothing_on_disk_keeps_node_and_cli_js()
    {
        var paths = Setup("bin/claude.exe", "MZ");
        Write("package.json", """{"bin":{"claude":"bin/claude.exe"}}""");
        File.Delete(HarnessLaunch.CliJs(paths, HarnessCatalog.ClaudeCode));
        File.Delete(Path.Combine(PackageDirectory(paths), "bin", "claude.exe"));
        var launch = HarnessLaunch.ForPaths(paths, HarnessCatalog.ClaudeCode);
        Assert.Equal((paths.NodeExecutable, 1), (launch.ExePath, launch.Arguments.Count));
    }

    [Fact]
    public void Bin_pointing_outside_package_is_ignored()
    {
        var paths = Setup("bin/claude.exe", "MZ");
        Write("package.json", """{"bin":{"claude":"..\\..\\evil.exe"}}""");
        Assert.Null(HarnessLaunch.NativeExecutable(paths, HarnessCatalog.ClaudeCode));
        Write("package.json", "not json");
        Assert.Null(HarnessLaunch.NativeExecutable(paths, HarnessCatalog.ClaudeCode));
    }

    /// <summary>Каталог пакета, нормализованный (имя со scope содержит «/»).</summary>
    private string PackageDirectory(HarnessPaths paths) => Path.GetFullPath(Path.Combine(paths.InstallDirectory, "node_modules", HarnessCatalog.ClaudeCodeNpmPackage));

    private HarnessPaths Setup(string cliJs, string cliJsContent)
    {
        var install = Path.Combine(_root, "harnesses", "claude", "2.1.354");
        var node = Path.Combine(_root, "runtime", "node", "v26", "node.exe");
        Directory.CreateDirectory(Path.Combine(install, "node_modules", HarnessCatalog.ClaudeCodeNpmPackage));
        Directory.CreateDirectory(Path.GetDirectoryName(node)!);
        File.WriteAllText(node, "node");
        Write(cliJs, cliJsContent);
        return new HarnessPaths("claude", "2.1.354", install, Path.Combine(install, "node_modules", ".bin", "claude.cmd"), node);
    }

    private void Write(string relative, string content)
    {
        var path = Path.GetFullPath(Path.Combine(_root, "harnesses", "claude", "2.1.354", "node_modules", HarnessCatalog.ClaudeCodeNpmPackage, relative));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }
}
