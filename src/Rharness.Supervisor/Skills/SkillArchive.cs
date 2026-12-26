using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Skills;

/// <summary>
/// Работа с архивом навыка через <see cref="IFileSystem"/> (потоки): распаковка — находим <c>SKILL.md</c> (с предпочтением
/// подкаталога <c>prefer</c> — так из zipball репозитория берём нужный навык, а не первый попавшийся), корень навыка —
/// его каталог; записи вне корня игнорируются, выход за пределы (<c>..</c>, абсолютный путь) — ошибка. Локальный каталог
/// упаковываем в zip сами (только <c>SKILL.md</c>: перечислять файлы IFileSystem не умеет).
/// </summary>
internal static class SkillArchive
{
    private static readonly Regex FrontmatterField = new(@"^(name|description):\s*(.*)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static void Extract(IFileSystem fileSystem, string zipPath, string target, string? prefer)
    {
        using var archive = new ZipArchive(fileSystem.OpenRead(zipPath), ZipArchiveMode.Read);
        var entries = archive.Entries.Where(entry => entry.Name.Length > 0).ToArray();
        var candidates = entries.Where(entry => entry.Name.Equals(SkillStore.SkillFile, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (candidates.Length == 0)
        {
            throw new InvalidDataException("в архиве нет SKILL.md");
        }

        var chosen = prefer is null ? Shortest(candidates) : candidates.FirstOrDefault(entry => Directory(entry).EndsWith("/" + prefer, StringComparison.OrdinalIgnoreCase)) ?? Shortest(candidates);
        var root = Directory(chosen);
        fileSystem.DeleteDirectory(target);
        fileSystem.CreateDirectory(target);
        foreach (var entry in entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (!name.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                continue; // соседние навыки репозитория и служебные файлы
            }

            var relative = name[root.Length..];
            if (relative.Length == 0 || relative.StartsWith('/') || relative.Split('/').Any(segment => segment == ".."))
            {
                throw new InvalidDataException($"запись архива вне каталога навыка: {entry.FullName}");
            }

            var destination = Path.Combine(target, relative.Replace('/', Path.DirectorySeparatorChar));
            fileSystem.CreateDirectory(Path.GetDirectoryName(destination)!);
            using var output = fileSystem.OpenWrite(destination);
            using var input = entry.Open();
            input.CopyTo(output);
        }
    }

    /// <summary>Zip из локального каталога: одна запись <c>&lt;каталог&gt;/SKILL.md</c>; файла нет — ошибка.</summary>
    public static void BuildFromDirectory(IFileSystem fileSystem, string directory, string zipPath)
    {
        var markdown = fileSystem.ReadAllText(Path.Combine(directory, SkillStore.SkillFile));
        using var output = fileSystem.OpenWrite(zipPath);
        using var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        var entry = archive.CreateEntry(Path.GetFileName(directory.TrimEnd('/', '\\')) + "/" + SkillStore.SkillFile);
        using var stream = entry.Open();
        var bytes = Encoding.UTF8.GetBytes(markdown);
        stream.Write(bytes, 0, bytes.Length);
    }

    /// <summary>YAML frontmatter SKILL.md (первая строка <c>---</c>): name и description; многострочные <c>|</c>/<c>&gt;</c> — склеиваем.</summary>
    public static (string? Name, string? Description) Frontmatter(string markdown)
    {
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        if (lines.Length == 0 || lines[0].Trim() != "---")
        {
            return (null, null);
        }

        string? name = null, description = null;
        for (var i = 1; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd();
            if (line == "---")
            {
                break;
            }

            var match = FrontmatterField.Match(line);
            if (!match.Success)
            {
                continue;
            }

            var value = match.Groups[2].Value.Trim().Trim('"', '\'');
            if (value is ">" or ">-" or "|" or "|-")
            {
                List<string> parts = [];
                while (i + 1 < lines.Length && (lines[i + 1].StartsWith(' ') || lines[i + 1].StartsWith('\t')))
                {
                    parts.Add(lines[++i].Trim());
                }

                value = string.Join(" ", parts);
            }

            if (match.Groups[1].Value.Equals("name", StringComparison.OrdinalIgnoreCase))
            {
                name = value is { Length: > 0 } ? value : null;
            }
            else
            {
                description = value is { Length: > 0 } ? value : null;
            }
        }

        return (name, description);
    }

    private static ZipArchiveEntry Shortest(ZipArchiveEntry[] candidates) => candidates.OrderBy(entry => entry.FullName.Length).First();

    /// <summary>Каталог записи с <c>/</c> на конце (для корневого SKILL.md — пустая строка).</summary>
    private static string Directory(ZipArchiveEntry entry)
    {
        var name = entry.FullName.Replace('\\', '/');
        return name[..^entry.Name.Length];
    }
}
