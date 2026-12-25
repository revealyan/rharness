using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Tests.Harnesses;

/// <summary>Корень данных — <c>%LOCALAPPDATA%\rharness-data</c>: отдельно от каталога программы <c>rharness</c> (Velopack).</summary>
public class LocalAppDataPathProviderTests
{
    [Fact]
    public void Root_ВLocalAppData_ОтдельноОтКаталогаПрограммы()
    {
        var root = new LocalAppDataPathProvider(new SystemEnvironmentProvider()).Root;

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.Equal(Path.Combine(localAppData, "rharness-data"), root);
        Assert.NotEqual(Path.Combine(localAppData, "rharness"), root);
    }
}

/// <summary>Переменные окружения процесса — как есть.</summary>
public class SystemEnvironmentProviderTests
{
    private readonly SystemEnvironmentProvider environment = new();

    [Fact]
    public void GetEnvironmentVariable_Заданная_Значение()
    {
        Environment.SetEnvironmentVariable("RHARNESS_TEST_VALUE", "42");
        try
        {
            Assert.Equal("42", environment.GetEnvironmentVariable("RHARNESS_TEST_VALUE"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("RHARNESS_TEST_VALUE", null);
        }
    }

    [Fact]
    public void GetEnvironmentVariable_Незаданная_Null()
    {
        Assert.Null(environment.GetEnvironmentVariable("RHARNESS_TEST_VALUE_UNSET_" + Guid.NewGuid().ToString("N")));
    }
}
