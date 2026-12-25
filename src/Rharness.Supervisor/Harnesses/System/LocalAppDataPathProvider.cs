namespace Rharness.Supervisor.Harnesses;

/// <summary>
/// Домашние пути rharness: корень данных — <c>%LOCALAPPDATA%\rharness-data</c>. Не <c>rharness</c>: этот каталог
/// занимает установленная программа (Velopack ставит в <c>%LOCALAPPDATA%\rharness\current</c> и при удалении или
/// обновлении сносит/заменяет целиком), данные (харнесы, runtime) должны переживать и то, и другое.
/// Старый каталог <c>rharness</c> не мигрируем — харнесы доустановятся в новый по кнопке.
/// Каталог известной папки — основной источник; если система его не дала, берём переменную окружения <c>LOCALAPPDATA</c>.
/// </summary>
public sealed class LocalAppDataPathProvider(IEnvironmentProvider environment) : IPathProvider
{
    public const string RootDirectoryName = "rharness-data";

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
