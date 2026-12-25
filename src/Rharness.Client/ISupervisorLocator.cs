namespace Rharness.Client;

/// <summary>
/// Где лежит <c>rharness-supervisor.exe</c> (задача 9: рядом с оболочкой или путь из настройки). Оболочка спавнит
/// супервизора как потомка через <see cref="SupervisorClient.Spawn"/>; настройка подключается своей реализацией.
/// </summary>
public interface ISupervisorLocator
{
    /// <summary>Полный путь к исполнимому файлу или null — не найден.</summary>
    public string? Locate();

    /// <summary>Пути, где искали (в порядке проверки) — текст ошибки «не найден».</summary>
    public IReadOnlyList<string> Candidates();
}
