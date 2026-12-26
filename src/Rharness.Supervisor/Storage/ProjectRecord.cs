using Rharness.Protocol;

namespace Rharness.Supervisor.Storage;

/// <summary>
/// Строка <c>projects</c> (R0.3): папка, добавленная в список проектов сайдбара вручную. Сессии привязываются по пути
/// (<c>FindByPath</c>), «убрать из списка» ставит <see cref="ArchivedAt"/> и отвязывает сессии — строки остаются.
/// </summary>
/// <param name="ArchivedAt">Когда убрали из списка; null — в списке.</param>
public sealed record ProjectRecord(string Id, string Name, string Path, DateTime CreatedAt, DateTime? ArchivedAt = null)
{
    /// <summary>Путь как ключ: без крайних разделителей (Windows приводит <c>\</c> и регистр сама — сравнение в базе NOCASE).</summary>
    public static string NormalizePath(string path) => path.Trim().TrimEnd('\\', '/');

    /// <summary>Имя по умолчанию — последняя папка пути; корень диска — весь путь.</summary>
    public static string NameOf(string path)
    {
        var trimmed = NormalizePath(path);
        var index = trimmed.LastIndexOfAny(['\\', '/']);
        return index <= 0 ? trimmed : trimmed[(index + 1)..];
    }

    /// <summary>Строка протокола <c>project/list</c>.</summary>
    public ProjectInfo ToInfo() => new(Id, Name, Path, CreatedAt, ArchivedAt);
}
