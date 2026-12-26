using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>
/// Запуск установленного харнеса: node + cli.js (старая раскладка пакета); нативный exe по <c>package.json</c> «bin», когда
/// cli.js в пакете нет (Claude Code 2.1.3xx: <c>bin/claude.exe</c>); js-лаунчер из «bin» — приватным node (Codex: <c>bin/codex.js</c>,
/// R0.11a); ничего нет на диске — как раньше (каталоги тестов виртуальные); «bin» за пределами пакета не запускаем.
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
    public void CliJs_present_runs_private_node_withIt()
    {
        var paths = Setup(HarnessCatalog.ClaudeCode, "2.1.354", "cli.js", "console.log(1)");
        var launch = HarnessLaunch.ForPaths(paths, HarnessCatalog.ClaudeCode);
        Assert.Equal((paths.NodeExecutable, Path.GetDirectoryName(paths.NodeExecutable)), (launch.ExePath, launch.PathDirectory));
        Assert.Equal([HarnessLaunch.CliJs(paths, HarnessCatalog.ClaudeCode)], launch.Arguments);
    }

    [Fact]
    public void Native_exe_in_package_bin_runs_directly_when_no_cli_js()
    {
        var paths = Setup(HarnessCatalog.ClaudeCode, "2.1.354", "bin/claude.exe", "MZ");
        Write(paths, HarnessCatalog.ClaudeCode, "package.json", """{"name":"@anthropic-ai/claude-code","bin":{"claude":"bin/claude.exe"}}""");
        File.Delete(HarnessLaunch.CliJs(paths, HarnessCatalog.ClaudeCode));
        Assert.Equal(Path.Combine(PackageDirectory(paths, HarnessCatalog.ClaudeCode), "bin", "claude.exe"), HarnessLaunch.NativeExecutable(paths, HarnessCatalog.ClaudeCode));
        var launch = HarnessLaunch.ForPaths(paths, HarnessCatalog.ClaudeCode);
        Assert.Equal(Path.Combine(PackageDirectory(paths, HarnessCatalog.ClaudeCode), "bin", "claude.exe"), launch.ExePath);
        Assert.Empty(launch.Arguments);
        Assert.Equal(Path.GetDirectoryName(paths.NodeExecutable), launch.PathDirectory); // node — в PATH для хуков и MCP
    }

    [Fact]
    public void Js_launcher_in_package_bin_runs_with_private_node_when_no_cli_js()
    {
        // Codex 0.180.0: «bin» → bin/codex.js — лаунчер, который сам находит нативный бинарник платформенного пакета
        var paths = Setup(HarnessCatalog.Codex, "0.180.0", "bin/codex.js", "#!/usr/bin/env node");
        Write(paths, HarnessCatalog.Codex, "package.json", """{"name":"@openai/codex","bin":{"codex":"bin/codex.js"}}""");
        File.Delete(HarnessLaunch.CliJs(paths, HarnessCatalog.Codex));

        var launch = HarnessLaunch.ForPaths(paths, HarnessCatalog.Codex);

        Assert.Equal(paths.NodeExecutable, launch.ExePath);
        Assert.Equal([Path.Combine(PackageDirectory(paths, HarnessCatalog.Codex), "bin", "codex.js")], launch.Arguments);
        Assert.Equal(Path.GetDirectoryName(paths.NodeExecutable), launch.PathDirectory);
        Assert.Null(HarnessLaunch.NativeExecutable(paths, HarnessCatalog.Codex)); // нативного exe в «bin» нет
        Assert.Equal(Path.Combine(paths.InstallDirectory, @"node_modules\.bin\codex.cmd"), paths.EntryPoint); // маркер установки — на месте
    }

    [Fact]
    public void Bin_without_known_extension_falls_back_to_node_and_cli_js()
    {
        var paths = Setup(HarnessCatalog.Codex, "0.180.0", "bin/codex", "#!/bin/sh");
        Write(paths, HarnessCatalog.Codex, "package.json", """{"bin":{"codex":"bin/codex"}}""");
        File.Delete(HarnessLaunch.CliJs(paths, HarnessCatalog.Codex));

        Assert.Null(HarnessLaunch.PackageBin(paths, HarnessCatalog.Codex));
        var launch = HarnessLaunch.ForPaths(paths, HarnessCatalog.Codex);
        Assert.Equal(paths.NodeExecutable, launch.ExePath);
        Assert.Equal([HarnessLaunch.CliJs(paths, HarnessCatalog.Codex)], launch.Arguments);
    }

    [Fact]
    public void Nothing_on_disk_keeps_node_and_cli_js()
    {
        var paths = Setup(HarnessCatalog.ClaudeCode, "2.1.354", "bin/claude.exe", "MZ");
        Write(paths, HarnessCatalog.ClaudeCode, "package.json", """{"bin":{"claude":"bin/claude.exe"}}""");
        File.Delete(HarnessLaunch.CliJs(paths, HarnessCatalog.ClaudeCode));
        File.Delete(Path.Combine(PackageDirectory(paths, HarnessCatalog.ClaudeCode), "bin", "claude.exe"));
        var launch = HarnessLaunch.ForPaths(paths, HarnessCatalog.ClaudeCode);
        Assert.Equal((paths.NodeExecutable, 1), (launch.ExePath, launch.Arguments.Count));
    }

    [Fact]
    public void Bin_pointing_outside_package_is_ignored()
    {
        var paths = Setup(HarnessCatalog.ClaudeCode, "2.1.354", "bin/claude.exe", "MZ");
        Write(paths, HarnessCatalog.ClaudeCode, "package.json", """{"bin":{"claude":"..\\..\\evil.exe"}}""");
        Assert.Null(HarnessLaunch.NativeExecutable(paths, HarnessCatalog.ClaudeCode));
        Write(paths, HarnessCatalog.ClaudeCode, "package.json", "not json");
        Assert.Null(HarnessLaunch.NativeExecutable(paths, HarnessCatalog.ClaudeCode));
    }

    /// <summary>Каталог пакета, нормализованный (имя со scope содержит «/»).</summary>
    private static string PackageDirectory(HarnessPaths paths, HarnessDefinition harness) =>
        Path.GetFullPath(Path.Combine(paths.InstallDirectory, "node_modules", harness.NpmPackageName));

    private HarnessPaths Setup(HarnessDefinition harness, string version, string cliJs, string cliJsContent)
    {
        var install = Path.Combine(_root, "harnesses", harness.Name, version);
        var node = Path.Combine(_root, "runtime", "node", "v26", "node.exe");
        Directory.CreateDirectory(Path.Combine(install, "node_modules", harness.NpmPackageName));
        Directory.CreateDirectory(Path.GetDirectoryName(node)!);
        File.WriteAllText(node, "node");
        Write(new HarnessPaths(harness.Name, version, install, Path.Combine(install, harness.EntryPoint), node), harness, cliJs, cliJsContent);
        return new HarnessPaths(harness.Name, version, install, Path.Combine(install, harness.EntryPoint), node);
    }

    private void Write(HarnessPaths paths, HarnessDefinition harness, string relative, string content)
    {
        var path = Path.GetFullPath(Path.Combine(paths.InstallDirectory, "node_modules", harness.NpmPackageName, relative));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }
}
