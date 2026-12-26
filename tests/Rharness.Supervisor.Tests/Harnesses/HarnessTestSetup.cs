using System.Security.Cryptography;
using System.Text;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Tests.Harnesses;

/// <summary>
/// Сборка блока Harnesses на фейках: корень в несуществующем каталоге, память вместо диска,
/// http и процессы — заглушки. Реальная сеть не используется.
/// </summary>
public sealed class HarnessTestSetup
{
    public const string Root = @"C:\rharness-test";

    /// <summary>«Архив» Node на 200 КБ — четыре чтения по 64 КБ, чтобы прогресс дошёл до конца шага.</summary>
    public static byte[] NodeZipBytes { get; } = Encoding.UTF8.GetBytes(new string('z', 200_000));

    public static string NodeZipSha256 { get; } = Convert.ToHexStringLower(SHA256.HashData(NodeZipBytes));

    /// <summary>Выпуск Node с контрольной суммой тестового «архива».</summary>
    public static NodeRelease TestRelease { get; } = new("v99.0.0", NodeZipSha256);

    public FakePathProvider Paths { get; } = new(Root);

    public TestFileSystem FileSystem { get; } = new();

    public FakeHttpMessageHandler Http { get; }

    public FakeProcessRunner Runner { get; } = new();

    public HarnessCatalog Catalog { get; } = new();

    public HarnessRuntime Runtime { get; }

    public HarnessVersions Versions { get; }

    public HarnessInstaller Installer { get; }

    public HarnessLocator Locator { get; }

    public HarnessTestSetup(FakeHttpMessageHandler? http = null, NodeRelease? release = null)
    {
        Http = http ?? FakeHttpMessageHandler.ReturningBytes(NodeZipBytes);
        Runtime = new HarnessRuntime(Paths, FileSystem, Http.CreateClient, release ?? TestRelease);
        Versions = new HarnessVersions(Paths, FileSystem);
        Installer = new HarnessInstaller(FileSystem, Runner, Versions, Runtime);
        Locator = new HarnessLocator(Versions, Runtime);

        // Успешный «npm install»: кладёт точку входа в каталог установки — как настоящий; харнес узнаём по пакету в аргументах
        Runner.OnRun = request =>
        {
            var harness = Catalog.All.FirstOrDefault(h => request.Arguments.Contains(h.NpmPackageName + "@" + h.Version))
                ?? HarnessCatalog.ClaudeCode;
            FileSystem.WriteAllText(Path.Combine(request.WorkingDirectory, harness.EntryPoint), "@echo off");
            return Task.FromResult(new ProcessResult(0, "added 1 package in 3s", string.Empty));
        };
    }

    public HarnessDefinition Claude => HarnessCatalog.ClaudeCode;

    public HarnessDefinition Codex => HarnessCatalog.Codex;

    /// <summary>Помечает версию Claude Code установленной и делает её текущей.</summary>
    public void InstallClaudeVersion(string version) => InstallVersion(HarnessCatalog.ClaudeCode, version);

    /// <summary>Помечает версию Codex установленной и делает её текущей (R0.11a).</summary>
    public void InstallCodexVersion(string version) => InstallVersion(HarnessCatalog.Codex, version);

    private void InstallVersion(HarnessDefinition harness, string version)
    {
        FileSystem.WriteAllText(
            Path.Combine(Versions.InstallDirectory(harness.Name, version), HarnessVersions.InstalledMarkerFileName),
            version);
        Versions.SetCurrent(harness.Name, version);
    }
}

/// <summary>Корень rharness — любая строка; диск не трогается.</summary>
public sealed class FakePathProvider(string root) : IPathProvider
{
    public string Root { get; } = root;
}
