using System.IO.Compression;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Tests.Harnesses;

/// <summary>Настоящая файловая система во временном каталоге; zip собирается на лету — без сети.</summary>
public sealed class SystemFileSystemTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "rharness-tests", Guid.NewGuid().ToString("N"));

    private readonly SystemFileSystem fileSystem = new();

    public SystemFileSystemTests() => Directory.CreateDirectory(root);

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ЗаписьЧтениеПотоковУдаление()
    {
        var directory = Path.Combine(root, "a", "b");
        var file = Path.Combine(directory, "marker");
        fileSystem.CreateDirectory(directory);
        fileSystem.WriteAllText(file, "текст");
        Assert.True(fileSystem.FileExists(file));
        Assert.True(fileSystem.DirectoryExists(directory));
        Assert.Equal("текст", fileSystem.ReadAllText(file));
        Assert.Equal([directory], fileSystem.GetDirectories(Path.Combine(root, "a")));

        using (var stream = fileSystem.OpenWrite(file))
        {
            stream.Write("перезапись"u8);
        }

        using (var reader = new StreamReader(fileSystem.OpenRead(file)))
        {
            Assert.Equal("перезапись", reader.ReadToEnd());
        }

        fileSystem.DeleteFile(file);
        fileSystem.DeleteFile(file);
        fileSystem.DeleteDirectory(Path.Combine(root, "a"));
        fileSystem.DeleteDirectory(Path.Combine(root, "a"));
        Assert.False(fileSystem.DirectoryExists(directory));
        Assert.Empty(fileSystem.GetDirectories(Path.Combine(root, "a")));
    }

    [Fact]
    public void ExtractZip_ОтбрасываетКореньАрхива()
    {
        var zip = Path.Combine(root, "node.zip");
        var destination = Path.Combine(root, "runtime", "node", "v1");
        WriteZip(
            zip,
            ("node-v1-win-x64/", null),
            ("node-v1-win-x64/node.exe", "exe"),
            ("node-v1-win-x64/node_modules/npm/bin/npm-cli.js", "js"));

        fileSystem.ExtractZip(zip, destination, "node-v1-win-x64/");

        Assert.Equal("exe", File.ReadAllText(Path.Combine(destination, "node.exe")));
        Assert.Equal("js", File.ReadAllText(Path.Combine(destination, "node_modules", "npm", "bin", "npm-cli.js")));
        Assert.False(Directory.Exists(Path.Combine(destination, "node-v1-win-x64")));
    }

    [Fact]
    public void ExtractZip_ЗаписьВнеКорня_Ошибка()
    {
        var zip = Path.Combine(root, "mixed.zip");
        WriteZip(zip, ("node-v1-win-x64/node.exe", "exe"), ("README.md", "x"));

        var ex = Assert.Throws<InvalidDataException>(() => fileSystem.ExtractZip(zip, Path.Combine(root, "out"), "node-v1-win-x64/"));

        Assert.Contains("README.md", ex.Message);
    }

    [Fact]
    public void ExtractZip_ВыходЗаКаталог_Ошибка()
    {
        var zip = Path.Combine(root, "evil.zip");
        WriteZip(zip, ("node-v1-win-x64/../../evil.txt", "x"));

        Assert.Throws<InvalidDataException>(() => fileSystem.ExtractZip(zip, Path.Combine(root, "out", "v1"), "node-v1-win-x64/"));
        Assert.False(File.Exists(Path.Combine(root, "evil.txt")));
    }

    /// <summary>Собирает zip с записями «имя → содержимое»; null — запись-каталог.</summary>
    private static void WriteZip(string path, params (string Name, string? Content)[] entries)
    {
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, content) in entries)
        {
            var entry = archive.CreateEntry(name);
            if (content is not null)
            {
                using var writer = new StreamWriter(entry.Open());
                writer.Write(content);
            }
        }
    }
}
