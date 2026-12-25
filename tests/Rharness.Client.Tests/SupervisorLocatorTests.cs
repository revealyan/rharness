namespace Rharness.Client.Tests;

/// <summary>Поиск rharness-supervisor: путь из настройки (файл или папка), рядом с оболочкой, не найден — понятная ошибка.</summary>
public class SupervisorLocatorTests
{
    [Fact]
    public void НастройкаФайл_Найден()
    {
        using var dir = new TempDir();
        var exe = dir.CreateFile(SupervisorLocator.FileName);
        var located = new SupervisorLocator(configuredPath: exe).Locate();
        Assert.Equal(exe, located);
    }

    [Fact]
    public void НастройкаПапка_ExeВнутри()
    {
        using var dir = new TempDir();
        var exe = dir.CreateFile(SupervisorLocator.FileName);
        var located = new SupervisorLocator(configuredPath: dir.Path).Locate();
        Assert.Equal(exe, located);
    }

    [Fact]
    public void НастройкаНеСуществует_РядомСОболочкой()
    {
        using var dir = new TempDir();
        var exe = dir.CreateFile(SupervisorLocator.FileName);
        var locator = new SupervisorLocator(configuredPath: Path.Combine(dir.Path, "nope", "rharness-supervisor.exe"), baseDirectory: dir.Path);
        Assert.Equal(exe, locator.Locate());
        Assert.Equal(2, locator.Candidates().Count);
    }

    [Fact]
    public void НигдеНет_SpawnДаётSupervisorNotFoundСПутями()
    {
        using var dir = new TempDir();
        var configured = Path.Combine(dir.Path, "configured");
        var locator = new SupervisorLocator(configuredPath: configured, baseDirectory: dir.Path);

        var error = Assert.Throws<SupervisorNotFoundException>(() => SupervisorClient.Spawn(locator));

        Assert.Equal(locator.Candidates(), error.Probed);
        Assert.Contains(configured, error.Message);
        Assert.Contains(dir.Path, error.Message);
    }

    [Fact]
    public void ПеременныеОкруженияРаскрываются()
    {
        using var dir = new TempDir();
        var exe = dir.CreateFile(SupervisorLocator.FileName);
        Environment.SetEnvironmentVariable("RHARNESS_TEST_DIR", dir.Path);
        try
        {
            Assert.Equal(exe, new SupervisorLocator(configuredPath: "%RHARNESS_TEST_DIR%").Locate());
        }
        finally
        {
            Environment.SetEnvironmentVariable("RHARNESS_TEST_DIR", null);
        }
    }

    /// <summary>Временная папка с пустым «exe» — локатору хватает существования файла, запуск не пробуем.</summary>
    private sealed class TempDir : IDisposable
    {
        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rharness-locator-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public string CreateFile(string name)
        {
            var file = System.IO.Path.Combine(Path, name);
            File.WriteAllText(file, "");
            return file;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
                // файл ещё держится — временная папка, переживёт
            }
        }
    }
}
