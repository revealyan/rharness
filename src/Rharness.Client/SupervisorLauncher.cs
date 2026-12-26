using System.Diagnostics;

namespace Rharness.Client;

/// <summary>
/// Запуск <c>rharness-supervisor</c> отдельным процессом в режиме standalone (АДР-002, R0.5b): <c>--standalone</c>, при желании
/// <c>--pipe</c> и <c>--root</c>. Без окна, без каналов stdio — супервизор живёт своей жизнью, оболочка подключается к его
/// пайпам (<see cref="SupervisorClient.AttachAsync"/>) и переживает его запуск; при закрытии окна он остаётся (таймаут простоя —
/// на нём). Если пайпы с таким именем уже заняты, новый процесс тут же выйдет с кодом 0 («уже работает») — это не ошибка запуска.
/// stderr не перехватываем: лог супервизора — по каналу (<c>supervisor/logs/tail</c>).
/// </summary>
public static class SupervisorLauncher
{
    private const string StandaloneOption = "--standalone";

    /// <summary>Аргументы командной строки для standalone-режима.</summary>
    public static IReadOnlyList<string> StandaloneArguments(string? pipeName = null, string? dataRoot = null)
    {
        var list = new List<string>(5) { StandaloneOption };
        if (!string.IsNullOrWhiteSpace(pipeName))
        {
            list.Add("--pipe");
            list.Add(pipeName);
        }

        if (!string.IsNullOrWhiteSpace(dataRoot))
        {
            list.Add("--root");
            list.Add(dataRoot);
        }

        return list;
    }

    /// <summary>То же по локатору (оболочка): exe не найден — <see cref="SupervisorNotFoundException"/> с путями поиска.</summary>
    public static Process StartStandalone(ISupervisorLocator locator, string? pipeName = null, string? dataRoot = null) =>
        StartStandalone(locator.Locate() ?? throw new SupervisorNotFoundException(locator.Candidates()), pipeName, dataRoot);

    /// <summary>
    /// Запускает <paramref name="exePath"/> отдельным процессом. <see cref="Process.Start"/> может не удаться (нет файла,
    /// доступ) — исключение наружу: вызывающий решает, откатываться ли на потомка. Ничего не ждём: готовность пайпов
    /// проверяет подключение.
    /// </summary>
    public static Process StartStandalone(string exePath, string? pipeName = null, string? dataRoot = null)
    {
        var startInfo = new ProcessStartInfo(exePath) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in StandaloneArguments(pipeName, dataRoot))
        {
            startInfo.ArgumentList.Add(argument);
        }

        return Process.Start(startInfo) ?? throw new InvalidOperationException($"Не удалось запустить {exePath}.");
    }
}
