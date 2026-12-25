using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Tests.Harnesses;

/// <summary>Каталог отдаёт закреплённые версии; в сборке 1 — только Claude Code.</summary>
public class HarnessCatalogTests
{
    private readonly HarnessCatalog catalog = new();

    [Fact]
    public void Catalog_ОтдаётЗакреплённуюВерсиюClaudeCode()
    {
        var claude = catalog.Find("claude-code");

        Assert.NotNull(claude);
        Assert.Equal("Claude Code", claude.Title);
        Assert.Equal("2.1.354", claude.Version);
        Assert.Equal("@anthropic-ai/claude-code", claude.NpmPackageName);
        Assert.Equal(@"node_modules\.bin\claude.cmd", claude.EntryPoint);
        Assert.Equal([claude], catalog.All);
    }

    [Fact]
    public void Find_ИмяБезУчётаРегистра_НеизвестныйNull()
    {
        Assert.Equal(HarnessCatalog.ClaudeCode, catalog.Find("Claude-Code"));
        Assert.Null(catalog.Find("codex"));
        Assert.Null(catalog.Find(string.Empty));
    }

    [Fact]
    public void NodeRelease_ЗакреплёнВыпускСКонтрольнойСуммойИзShasums()
    {
        Assert.Equal("v26.15.1", NodeRelease.Pinned.Version);
        Assert.Equal("d2547f11d5f9b9d227c73ae32ce7c47ea9acfdf1fe77421268909c5e0c37de1e", NodeRelease.Pinned.Sha256);
        Assert.Equal("node-v26.15.1-win-x64.zip", NodeRelease.Pinned.ArchiveFileName);
        Assert.Equal("https://nodejs.org/dist/v26.15.1/node-v26.15.1-win-x64.zip", NodeRelease.Pinned.DownloadUrl);
        Assert.Equal("node-v26.15.1-win-x64/", NodeRelease.Pinned.ArchiveRoot);
    }
}
