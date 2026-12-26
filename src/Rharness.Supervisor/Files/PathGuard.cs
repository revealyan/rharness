namespace Rharness.Supervisor.Files;

/// <summary>
/// Безопасность путей (docs/protocol.md, раздел 11): все методы <c>files/*</c> и <c>git/*</c> принимают <c>projectPath</c>
/// (корень) и относительный <c>path</c>. Корень канонизируется (<see cref="Path.GetFullPath"/>, без хвостового разделителя),
/// путь обязан остаться внутри корня — и по записи (без «..», не абсолютный), и по факту (симлинк или джанкшн не ведёт наружу).
/// Нарушение — -32602 <c>{field:"path", reason:"outsideProject"}</c>. Пути в ответах — с «/», относительно корня.
/// </summary>
public static class PathGuard
{
    /// <summary>Корень из <c>projectPath</c>: обязательное поле, полный путь без хвостового разделителя. Существование не проверяет.</summary>
    public static string RequireRoot(string? projectPath) => Path.TrimEndingDirectorySeparator(FullPath(FileErrors.Require(projectPath, "projectPath"), "projectPath"));

    /// <summary>Корень, который есть на диске и это каталог; иначе -32009 PROJECT_NOT_FOUND (как у session/start).</summary>
    public static string RequireExistingRoot(string? projectPath)
    {
        var root = RequireRoot(projectPath);
        if (!Directory.Exists(root))
        {
            throw FileErrors.ProjectNotFound(projectPath!);
        }

        return root;
    }

    /// <summary>
    /// Полный путь к <paramref name="path"/> внутри корня; пустой путь — сам корень. Разделитель «/» понимается как
    /// родной. Абсолютный путь, «..» наружу и симлинк/джанкшн наружу — <see cref="FileErrors.OutsideProject"/>.
    /// Существование не проверяет — методы сами решают, чего ждут (файл, каталог, «нет» → -32022).
    /// </summary>
    public static string Resolve(string root, string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return root;
        }

        if (Path.IsPathRooted(path))
        {
            throw FileErrors.OutsideProject(path);
        }

        var full = FullPath(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar)), "path");
        EnsureInside(root, full, path);
        EnsureInside(RealPath(root), RealPath(full), path);
        return full;
    }

    /// <summary><see cref="Path.GetFullPath"/> с ошибкой -32602 (а не -32603) на недопустимых символах и слишком длинном пути.</summary>
    private static string FullPath(string path, string field)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception e) when (e is ArgumentException or PathTooLongException or NotSupportedException)
        {
            throw FileErrors.InvalidPath(field, path);
        }
    }

    /// <summary>Путь относительно корня с «/»; сам корень — пустая строка.</summary>
    public static string Relative(string root, string fullPath)
    {
        var relative = Path.GetRelativePath(root, fullPath);
        return relative == "." ? string.Empty : relative.Replace(Path.DirectorySeparatorChar, '/');
    }

    /// <summary>Внутри ли <paramref name="full"/> корня: относительный путь без «..» и без другой буквы диска.</summary>
    private static void EnsureInside(string root, string full, string path)
    {
        var relative = Path.GetRelativePath(root, full);
        if (relative == ".." || relative.StartsWith("..\\", StringComparison.Ordinal) || relative.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(relative))
        {
            throw FileErrors.OutsideProject(path);
        }
    }

    /// <summary>
    /// Реальный путь: каждый существующий компонент, оказавшийся симлинком или джанкшн, заменяется целью (цепочки — до конца,
    /// как <c>ResolveLinkTarget(true)</c>). Несуществующие и недоступные компоненты остаются как есть — читать их всё равно нечего,
    /// а по записи они уже проверены на «..».
    /// </summary>
    internal static string RealPath(string full)
    {
        var current = Path.GetPathRoot(full) ?? string.Empty;
        foreach (var segment in full[current.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            try
            {
                var directory = new DirectoryInfo(current);
                FileSystemInfo info = directory.Exists ? directory : new FileInfo(current);
                if (info.Exists && info.LinkTarget is { } target)
                {
                    current = info.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? Path.GetFullPath(Path.Combine(Path.GetDirectoryName(current)!, target));
                }
            }
            catch (IOException)
            {
                // компонент недоступен (долгий путь, нет прав) — оставляем как есть
            }
        }

        return current;
    }
}
