using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Tests.Harnesses;

/// <summary>Каталог отдаёт закреплённые версии Claude Code и Codex; поиск по имени без учёта регистра.</summary>
public class HarnessCatalogTests
{
    private readonly HarnessCatalog catalog = new();

    [Fact]
    public void Catalog_ОтдаётЗакреплённуюВерсиюClaudeCode()
    {
        var claude = catalog.Find("claude");

        Assert.NotNull(claude);
        Assert.Equal("Claude Code", claude.Title);
        Assert.Equal("2.1.354", claude.Version);
        Assert.Equal("@anthropic-ai/claude-code", claude.NpmPackageName);
        Assert.Equal(@"node_modules\.bin\claude.cmd", claude.EntryPoint);
    }

    [Fact]
    public void Catalog_ОтдаётЗакреплённуюВерсиюCodex()
    {
        var codex = catalog.Find("codex");

        Assert.NotNull(codex);
        Assert.Equal("Codex", codex.Title);
        Assert.Equal("0.180.0", codex.Version);
        Assert.Equal("@openai/codex", codex.NpmPackageName);
        Assert.Equal(@"node_modules\.bin\codex.cmd", codex.EntryPoint);
        Assert.Equal(HarnessCatalog.Codex, codex);
    }

    [Fact]
    public void All_ДваХарнеса_ВПорядкеКаталога() =>
        Assert.Equal([HarnessCatalog.ClaudeCode, HarnessCatalog.Codex], catalog.All);

    [Fact]
    public void Find_ИмяБезУчётаРегистра_НеизвестныйNull()
    {
        Assert.Equal(HarnessCatalog.ClaudeCode, catalog.Find("Claude"));
        Assert.Equal(HarnessCatalog.Codex, catalog.Find("CODEX"));
        Assert.Null(catalog.Find("gemini"));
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
