using System.Diagnostics;

namespace Rharness.Presentation.Session;

/// <summary>
/// Открыть файл проекта внешним приложением (панель «Файлы»: PDF и видео без встроенного рендера, «открыть внешним»
/// у любого файла, каталог — в explorer). Путь — с <c>/</c>, относительно корня проекта. Реализация по умолчанию —
/// системная ассоциация (<see cref="Process.Start"/> с UseShellExecute); в тесты подставляется заглушка.
/// </summary>
public interface IExternalFiles
{
    /// <summary>Открыть файл приложением по ассоциации (или в explorer — каталог).</summary>
    void Open(string projectPath, string relativePath);

    /// <summary>Показать в explorer (файл выделен); пустой <paramref name="relativePath"/> — сам каталог проекта.</summary>
    void Reveal(string projectPath, string relativePath);
}

/// <summary>Системные ассоциации Windows: файл — как при двойном клике, каталог — explorer, «показать» — <c>explorer /select</c>.</summary>
public sealed class ProcessExternalFiles : IExternalFiles
{
    public static readonly ProcessExternalFiles Instance = new();

    public void Open(string projectPath, string relativePath)
    {
        var full = Full(projectPath, relativePath);
        if (!Directory.Exists(projectPath))
        {
            return;
        }

        Process.Start(new ProcessStartInfo(full) { UseShellExecute = true });
    }

    public void Reveal(string projectPath, string relativePath)
    {
        if (!Directory.Exists(projectPath))
        {
            return;
        }

        var full = Full(projectPath, relativePath);
        if (relativePath.Length == 0 || Directory.Exists(full))
        {
            Process.Start(new ProcessStartInfo(full) { UseShellExecute = true });
            return;
        }

        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{full}\"") { UseShellExecute = true });
    }

    private static string Full(string projectPath, string relativePath) =>
        relativePath.Length == 0 ? projectPath : Path.Combine(projectPath, relativePath.Replace('/', Path.DirectorySeparatorChar));
}

/// <summary>Ничего не открывает (тесты); запоминает, что просили.</summary>
public sealed class FakeExternalFiles : IExternalFiles
{
    public List<(string Project, string Path)> Opened { get; } = [];

    public List<(string Project, string Path)> Revealed { get; } = [];

    public void Open(string projectPath, string relativePath) => Opened.Add((projectPath, relativePath));

    public void Reveal(string projectPath, string relativePath) => Revealed.Add((projectPath, relativePath));
}
