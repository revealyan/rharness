namespace Rharness.Supervisor.Harnesses;

/// <summary>
/// Домашние пути rharness: корень — <c>%LOCALAPPDATA%\rharness</c>. Каталог известной папки — основной источник;
/// если система его не дала, берём переменную окружения <c>LOCALAPPDATA</c>.
/// </summary>
public sealed class LocalAppDataPathProvider(IEnvironmentProvider environment) : IPathProvider
{
    public const string RootDirectoryName = "rharness";

    public string Root => Path.Combine(LocalAppData(), RootDirectoryName);

    private string LocalAppData()
    {
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrEmpty(folder))
        {
            return folder;
        }

        return environment.GetEnvironmentVariable("LOCALAPPDATA")
            ?? throw new InvalidOperationException("Не найден каталог %LOCALAPPDATA% — некуда ставить харнесы.");
    }
}
