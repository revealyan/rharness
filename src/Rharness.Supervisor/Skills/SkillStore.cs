using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Skills;

/// <summary>Id навыка как имя каталога: сегменты id (разделены <c>/</c>) из букв, цифр, <c>. _ -</c>, в имени каталога — через <c>__</c>.</summary>
public static class SkillIds
{
    public const int MaximumLength = 128;

    public static bool IsValid(string? id) =>
        id is { Length: > 0 and <= MaximumLength }
        && id.Split('/').All(segment => segment.Length > 0 && segment.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'));

    public static string DirectoryName(string id) => id.Replace("/", "__");
}

/// <summary>
/// Раскладка блока Skills в каталоге данных (<c>%LOCALAPPDATA%\rharness-data\skills</c>): <c>installed.json</c> —
/// реестр установленных, <c>archives\&lt;id&gt;.zip</c> — скачанный архив, <c>.claude\skills\&lt;id&gt;\SKILL.md</c> —
/// включённые навыки. Каталог <c>skills</c> целиком подаётся Claude Code флагом <c>--add-dir</c>: «Additional directory»
/// в документации — навыки из <c>.claude\skills</c> добавленного каталога, не трогая <c>~/.claude</c>.
/// Выключенный навык лежит только архивом; toggle — распаковать или убрать каталог.
/// </summary>
public sealed class SkillStore(IFileSystem fileSystem, IPathProvider paths)
{
    public const string DirectoryName = "skills";

    public const string InstalledFileName = "installed.json";

    public const string ArchivesDirectoryName = "archives";

    public const string SkillFile = "SKILL.md";

    private const int FormatVersion = 1;

    private readonly StateFile<SkillsDocument> document =
        new(fileSystem, Path.Combine(paths.Root, DirectoryName, InstalledFileName), SkillsJson.Files.SkillsDocument, () => new SkillsDocument(FormatVersion, []));

    /// <summary>Каталог для <c>--add-dir</c>.</summary>
    public string Root => Path.Combine(paths.Root, DirectoryName);

    public string InstalledFile => Path.Combine(Root, InstalledFileName);

    public string ArchivesDirectory => Path.Combine(Root, ArchivesDirectoryName);

    /// <summary>Витрина: <c>skills\.claude\skills</c> — здесь Claude Code ищет <c>&lt;имя&gt;\SKILL.md</c>.</summary>
    public string ViewDirectory => Path.Combine(Root, ".claude", "skills");

    public string ViewOf(string directoryName) => Path.Combine(ViewDirectory, directoryName);

    public string ArchiveOf(string directoryName) => Path.Combine(ArchivesDirectory, directoryName + ".zip");

    public IReadOnlyList<SkillRecord> List() => document.Load().Skills.OrderBy(record => record.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    public SkillRecord? Get(string id) => document.Load().Skills.FirstOrDefault(record => record.Id == id);

    public bool HasEnabled() => document.Load().Skills.Any(record => record.Enabled);

    public void Save(IEnumerable<SkillRecord> records) => document.Save(new SkillsDocument(FormatVersion, records.ToList()));

    public void EnsureDirectories()
    {
        fileSystem.CreateDirectory(ViewDirectory);
        fileSystem.CreateDirectory(ArchivesDirectory);
    }
}
