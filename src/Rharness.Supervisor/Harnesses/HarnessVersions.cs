namespace Rharness.Supervisor.Harnesses;

/// <summary>
/// Установленные версии харнесов в <c>harnesses\&lt;имя&gt;\&lt;версия&gt;\</c> (АДР-005): несколько версий рядом,
/// файл-маркер «установка завершена» в каталоге версии, указатель <c>current</c> в каталоге харнеса,
/// переключение и откат. Кто ставит — <see cref="HarnessInstaller"/>.
/// </summary>
public sealed class HarnessVersions(IPathProvider paths, IFileSystem fileSystem)
{
    /// <summary>Маркер в каталоге версии: файл написан — установка завершилась; внутри — версия.</summary>
    public const string InstalledMarkerFileName = ".rharness-installed";

    /// <summary>Указатель на текущую версию в каталоге харнеса; внутри — версия.</summary>
    public const string CurrentFileName = "current";

    public string HarnessRoot(string harness) => Path.Combine(paths.Root, "harnesses", harness);

    public string InstallDirectory(string harness, string version) => Path.Combine(HarnessRoot(harness), version);

    /// <summary>Каталог с маркером — версия установлена; каталог без маркера — оборванная установка.</summary>
    public bool IsInstalled(string harness, string version) => fileSystem.FileExists(MarkerPath(harness, version));

    /// <summary>Установленные версии по возрастанию; каталог без маркера не считается.</summary>
    public IReadOnlyList<string> GetInstalledVersions(string harness)
    {
        var root = HarnessRoot(harness);
        var names = fileSystem.GetDirectories(root)
            .Select(directory => Path.GetFileName(directory))
            .Where(name => name is not null && fileSystem.FileExists(Path.Combine(root, name, InstalledMarkerFileName)))
            .Select(name => name!)
            .ToList();
        names.Sort(CompareVersions);
        return names;
    }

    /// <summary>Текущая версия или null — указателя нет или он смотрит на неустановленную версию.</summary>
    public string? GetCurrent(string harness)
    {
        var current = ReadText(CurrentPath(harness));
        return current is not null && IsInstalled(harness, current) ? current : null;
    }

    /// <summary>Переключает указатель; версия должна быть установлена.</summary>
    public void SetCurrent(string harness, string version)
    {
        if (!IsInstalled(harness, version))
        {
            throw new InvalidOperationException($"Версия {version} харнеса {harness} не установлена.");
        }

        fileSystem.WriteAllText(CurrentPath(harness), version);
    }

    /// <summary>Откат: делает текущей ближайшую младшую установленную версию и возвращает её; младших нет — ошибка.</summary>
    public string Rollback(string harness)
    {
        var current = GetCurrent(harness)
            ?? throw new InvalidOperationException($"У харнеса {harness} нет текущей версии — откатить не на что.");

        var target = GetInstalledVersions(harness).LastOrDefault(version => CompareVersions(version, current) < 0)
            ?? throw new InvalidOperationException($"У харнеса {harness} нет версии младше {current} — откатить не на что.");

        SetCurrent(harness, target);
        return target;
    }

    /// <summary>Пишет маркер «версия установлена» — установщик после успешного npm install.</summary>
    public void MarkInstalled(string harness, string version) =>
        fileSystem.WriteAllText(MarkerPath(harness, version), version);

    private string MarkerPath(string harness, string version) =>
        Path.Combine(InstallDirectory(harness, version), InstalledMarkerFileName);

    private string CurrentPath(string harness) => Path.Combine(HarnessRoot(harness), CurrentFileName);

    private string? ReadText(string path)
    {
        var text = fileSystem.FileExists(path) ? fileSystem.ReadAllText(path).Trim() : null;
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>Обе версии читаются как System.Version — сравниваем по числам (2.1.9 &lt; 2.1.10); иначе — по строке.</summary>
    private static int CompareVersions(string a, string b) =>
        Version.TryParse(a, out var left) && Version.TryParse(b, out var right)
            ? left.CompareTo(right)
            : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
}
