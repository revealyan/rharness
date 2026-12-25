using System.Text;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Tests.Harnesses;

/// <summary>
/// Файловая система в памяти: каталоги — множество путей, файлы — путь → байты. Диск не трогает.
/// Распаковка zip кладёт в каталог фиктивный <c>node.exe</c> и запоминает вызов.
/// </summary>
public sealed class TestFileSystem : IFileSystem
{
    private readonly HashSet<string> directories = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, byte[]> files = new(StringComparer.OrdinalIgnoreCase);

    public List<(string ZipPath, string Destination, string Prefix)> Extractions { get; } = [];

    public IReadOnlyDictionary<string, byte[]> Files => files;

    public bool FileExists(string path) => files.ContainsKey(path);

    public bool DirectoryExists(string path) => directories.Contains(path);

    public void CreateDirectory(string path) => directories.Add(path);

    public void DeleteDirectory(string path)
    {
        directories.RemoveWhere(d => IsInside(d, path));
        foreach (var file in files.Keys.Where(f => IsInside(f, path)).ToArray())
        {
            files.Remove(file);
        }
    }

    public void DeleteFile(string path) => files.Remove(path);

    public IReadOnlyList<string> GetDirectories(string path) =>
        directories.Where(d => IsInside(d, path) && Path.GetDirectoryName(d)!.Equals(path, StringComparison.OrdinalIgnoreCase)).ToArray();

    public string ReadAllText(string path) => Encoding.UTF8.GetString(files[path]);

    public void WriteAllText(string path, string text) => files[path] = Encoding.UTF8.GetBytes(text);

    public Stream OpenRead(string path) => new MemoryStream(files[path], writable: false);

    public Stream OpenWrite(string path) => new WriteBackStream(path, this);

    public void Replace(string source, string destination)
    {
        files[destination] = files[source];
        files.Remove(source);
    }

    public void ExtractZip(string zipPath, string destinationDirectory, string entryPrefix)
    {
        Extractions.Add((zipPath, destinationDirectory, entryPrefix));
        directories.Add(destinationDirectory);
        files[Path.Combine(destinationDirectory, "node.exe")] = "fake node"u8.ToArray();
    }

    /// <summary>Путь равен каталогу или лежит внутри него.</summary>
    private static bool IsInside(string candidate, string directory) =>
        candidate.Equals(directory, StringComparison.OrdinalIgnoreCase)
        || candidate.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>Поток записи, который при закрытии кладёт содержимое в словарь — как настоящий файл.</summary>
    private sealed class WriteBackStream(string path, TestFileSystem owner) : MemoryStream
    {
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                owner.files[path] = ToArray();
            }

            base.Dispose(disposing);
        }
    }
}
