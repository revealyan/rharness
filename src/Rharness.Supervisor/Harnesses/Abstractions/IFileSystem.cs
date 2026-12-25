namespace Rharness.Supervisor.Harnesses;

/// <summary>
/// Файловая система — минимум операций, нужных блоку Harnesses. Настоящая — <see cref="SystemFileSystem"/>,
/// в тестах подменяется памятью. Удаляющие операции идемпотентны: нет файла или каталога — не ошибка.
/// </summary>
public interface IFileSystem
{
    bool FileExists(string path);

    bool DirectoryExists(string path);

    /// <summary>Создаёт каталог вместе с родителями; уже есть — не ошибка.</summary>
    void CreateDirectory(string path);

    /// <summary>Удаляет каталог со всем содержимым.</summary>
    void DeleteDirectory(string path);

    void DeleteFile(string path);

    /// <summary>Прямые подкаталоги; каталога нет — пусто.</summary>
    IReadOnlyList<string> GetDirectories(string path);

    string ReadAllText(string path);

    void WriteAllText(string path, string text);

    Stream OpenRead(string path);

    /// <summary>Открывает файл на запись с перезаписью; каталог должен существовать.</summary>
    Stream OpenWrite(string path);

    /// <summary>
    /// Атомарно подменяет <paramref name="destination"/> содержимым <paramref name="source"/> (тот же том): источник
    /// исчезает, читатель видит либо старый файл, либо новый целиком. Назначения не было — просто появляется.
    /// </summary>
    void Replace(string source, string destination);

    /// <summary>
    /// Распаковывает zip в каталог, отбрасывая у записей общий префикс пути — корневую папку архива
    /// (например, <c>node-v26.15.1-win-x64/</c>). Запись вне префикса или с выходом за пределы каталога — ошибка.
    /// </summary>
    void ExtractZip(string zipPath, string destinationDirectory, string entryPrefix);
}
