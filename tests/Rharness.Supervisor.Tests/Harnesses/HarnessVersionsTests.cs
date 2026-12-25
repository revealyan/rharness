using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Tests.Harnesses;

/// <summary>Версии: 0 / 1 / 2 установленных, указатель current, переключение, откат.</summary>
public class HarnessVersionsTests
{
    private const string Harness = "claude-code";

    private readonly HarnessTestSetup setup = new();

    private HarnessVersions Versions => setup.Versions;

    private void AddVersionDirectory(string version, bool marker = true)
    {
        setup.FileSystem.CreateDirectory(Versions.InstallDirectory(Harness, version));
        if (marker)
        {
            Versions.MarkInstalled(Harness, version);
        }
    }

    [Fact]
    public void GetInstalledVersions_НичегоНеСтавили_Пусто()
    {
        Assert.Empty(Versions.GetInstalledVersions(Harness));
        Assert.Null(Versions.GetCurrent(Harness));
        Assert.False(Versions.IsInstalled(Harness, "2.1.354"));
        Assert.Throws<InvalidOperationException>(() => Versions.Rollback(Harness));
        Assert.Equal(
            Path.Combine(HarnessTestSetup.Root, "harnesses", "claude-code", "2.1.354"),
            Versions.InstallDirectory(Harness, "2.1.354"));
    }

    [Fact]
    public void GetInstalledVersions_ОднаВерсия()
    {
        AddVersionDirectory("2.1.354");

        Assert.Equal(["2.1.354"], Versions.GetInstalledVersions(Harness));
        Assert.True(Versions.IsInstalled(Harness, "2.1.354"));
        Assert.False(Versions.IsInstalled(Harness, "2.1.353"));
        Assert.Null(Versions.GetCurrent(Harness));
    }

    [Fact]
    public void GetInstalledVersions_ДвеВерсииПоВозрастанию_КаталогБезМаркераНеСчитает()
    {
        AddVersionDirectory("2.1.10");
        AddVersionDirectory("2.1.9");
        AddVersionDirectory("2.1.11", marker: false);

        Assert.Equal(["2.1.9", "2.1.10"], Versions.GetInstalledVersions(Harness));
    }

    [Fact]
    public void SetCurrent_Переключает()
    {
        AddVersionDirectory("2.1.9");
        AddVersionDirectory("2.1.10");

        Versions.SetCurrent(Harness, "2.1.10");
        Assert.Equal("2.1.10", Versions.GetCurrent(Harness));

        Versions.SetCurrent(Harness, "2.1.9");
        Assert.Equal("2.1.9", Versions.GetCurrent(Harness));
        Assert.Equal("2.1.9", setup.FileSystem.ReadAllText(Path.Combine(Versions.HarnessRoot(Harness), "current")));
    }

    [Fact]
    public void SetCurrent_НеУстановленная_Ошибка()
    {
        AddVersionDirectory("2.1.354");

        Assert.Throws<InvalidOperationException>(() => Versions.SetCurrent(Harness, "2.1.353"));
        Assert.Null(Versions.GetCurrent(Harness));
    }

    [Fact]
    public void Rollback_НаБлижайшуюМладшую_ПотомОшибка()
    {
        AddVersionDirectory("2.1.9");
        AddVersionDirectory("2.1.10");
        AddVersionDirectory("2.1.11");
        Versions.SetCurrent(Harness, "2.1.11");

        Assert.Equal("2.1.10", Versions.Rollback(Harness));
        Assert.Equal("2.1.10", Versions.GetCurrent(Harness));

        Assert.Equal("2.1.9", Versions.Rollback(Harness));
        Assert.Throws<InvalidOperationException>(() => Versions.Rollback(Harness));
        Assert.Equal("2.1.9", Versions.GetCurrent(Harness));
    }

    [Fact]
    public void GetCurrent_УказательНаНеУстановленную_Null()
    {
        setup.FileSystem.WriteAllText(Path.Combine(Versions.HarnessRoot(Harness), "current"), "9.9.9");

        Assert.Null(Versions.GetCurrent(Harness));
    }
}
