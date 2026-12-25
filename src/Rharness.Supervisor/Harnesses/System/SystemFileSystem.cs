using System.IO.Compression;

namespace Rharness.Supervisor.Harnesses;

/// <summary>
/// Настоящая файловая система на BCL. Распаковка zip отбрасывает корневую папку архива и не даёт записям
/// выйти за пределы каталога назначения (zip-slip).
/// </summary>
public sealed class SystemFileSystem : IFileSystem
{
    public bool FileExists(string path) => File.Exists(path);

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    public void DeleteDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    public void DeleteFile(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    public IReadOnlyList<string> GetDirectories(string path) =>
        Directory.Exists(path) ? Directory.GetDirectories(path) : [];

    public string ReadAllText(string path) => File.ReadAllText(path);

    public void WriteAllText(string path, string text) => File.WriteAllText(path, text);

    public Stream OpenRead(string path) => File.OpenRead(path);

    public Stream OpenWrite(string path) => File.Open(path, FileMode.Create, FileAccess.Write, FileShare.None);

    /// <summary>MoveFileEx с MOVEFILE_REPLACE_EXISTING — на NTFS в пределах тома атомарно.</summary>
    public void Replace(string source, string destination) => File.Move(source, destination, overwrite: true);

    public void ExtractZip(string zipPath, string destinationDirectory, string entryPrefix)
    {
        var root = Path.GetFullPath(destinationDirectory);
        Directory.CreateDirectory(root);
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (!entry.FullName.StartsWith(entryPrefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Запись архива {entry.FullName} вне папки {entryPrefix}.");
            }

            var relative = entry.FullName[entryPrefix.Length..];
            if (relative.Length == 0)
            {
                continue;
            }

            var target = Path.GetFullPath(Path.Combine(root, relative));
            if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Запись архива {entry.FullName} выходит за пределы каталога {root}.");
            }

            if (entry.FullName.EndsWith('/'))
            {
                Directory.CreateDirectory(target);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
        }
    }
}
