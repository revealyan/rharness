using Rharness.Protocol;

namespace Rharness.Supervisor.Files;

/// <summary>Обход каталога без git: рекурсивно, <see cref="FileTree.SkippedDirectories"/> и джанкшны/симлинки-каталоги пропускаются (нет циклов и выходов наружу), пустые каталоги входят.</summary>
public sealed partial class FileTree
{
    private void AddWalkedEntries(string root, int depth, Dictionary<string, FileEntry> entries)
    {
        try
        {
            Walk(root, string.Empty, 1, depth, entries);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // корень недоступен — пустое дерево, ошибка чтения отдельного каталога не должна ронять метод
        }
    }

    private void Walk(string root, string relative, int level, int depth, Dictionary<string, FileEntry> entries)
    {
        string[] children;
        try
        {
            children = Directory.GetFileSystemEntries(relative.Length == 0 ? root : Path.Combine(root, relative));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return; // чужой закрытый каталог — пропускаем
        }

        foreach (var full in children)
        {
            var name = Path.GetFileName(full);
            var path = relative.Length == 0 ? name : relative + "/" + name;
            FileAttributes attributes;
            try
            {
                attributes = File.GetAttributes(full);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            if ((attributes & FileAttributes.Directory) != 0)
            {
                if (SkippedDirectories.Contains(name, StringComparer.OrdinalIgnoreCase) || (attributes & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }

                entries[path] = new FileEntry(path, FileKind.Dir, null, Directory.GetLastWriteTimeUtc(full), false);
                if (level < depth)
                {
                    Walk(root, path, level + 1, depth, entries);
                }
            }
            else
            {
                entries[path] = new FileEntry(path, FileKind.File, new FileInfo(full).Length, File.GetLastWriteTimeUtc(full), false);
            }
        }
    }
}
