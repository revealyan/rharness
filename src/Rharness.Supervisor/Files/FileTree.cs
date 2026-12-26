using Rharness.Protocol;
using Rharness.Supervisor.Git;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Files;

/// <summary>
/// Дерево файлов проекта для <c>files/tree</c> (features 3.5): плоский список с путями «/» относительно корня, отсортированный
/// по пути. В git-репозитории — как видит git: <c>ls-files --cached --others --exclude-standard</c> (индекс + некоммитнутое вне
/// .gitignore) и <c>--others --ignored --directory</c> (проигнорированное — свернувшимися каталогами вроде <c>node_modules/</c>,
/// с <c>ignored: true</c>; пустых каталогов нет — git их не знает). Нет репозитория или git — обход каталога с пропуском
/// <see cref="SkippedDirectories"/> и джанкшнов/симлинков. <paramref name="depth"/> режет по числу сегментов пути (каталоги
/// входят в список, даже если всё их содержимое глубже). Лимит записей — <see cref="MaxEntries"/>, сверх — <c>truncated</c>.
/// </summary>
public sealed partial class FileTree(GitRunner? git = null, int? maxEntries = null)
{
    public const int DefaultMaxEntries = 20_000;

    /// <summary>Что не показывается вне репозитория (в репозитории эти имена обычно в .gitignore) — список в коде, не настройка.</summary>
    public static readonly string[] SkippedDirectories = [".git", "bin", "obj", "node_modules"];

    public int MaxEntries { get; } = maxEntries ?? DefaultMaxEntries;

    public async Task<FilesTreeResult> ListAsync(string root, int? depth, CancellationToken ct)
    {
        var entries = new Dictionary<string, FileEntry>(StringComparer.Ordinal);
        var maxDepth = depth ?? int.MaxValue; // null — всё дерево
        if (maxDepth <= 0)
        {
            return new FilesTreeResult(root, [], false);
        }

        if (git is not null && IsRepository(root))
        {
            try
            {
                await AddGitEntriesAsync(root, maxDepth, entries, ct).ConfigureAwait(false);
            }
            catch (RpcException e) when (GitErrors.IsNotFound(e))
            {
                // git.exe не оказалось в PATH — дерево всё равно нужно, показываем обходом
                AddWalkedEntries(root, maxDepth, entries);
            }
        }
        else
        {
            AddWalkedEntries(root, maxDepth, entries);
        }

        var sorted = entries.Values.OrderBy(e => e.Path, StringComparer.Ordinal).Take(MaxEntries).ToArray();
        return new FilesTreeResult(root, sorted, sorted.Length < entries.Count);
    }

    /// <summary>Репозиторий ли папка: <c>.git</c> (каталог или файл worktree) в ней или в любом предке.</summary>
    public static bool IsRepository(string directory)
    {
        for (var current = directory; current is not null; current = Path.GetDirectoryName(current))
        {
            var dotGit = Path.Combine(current, ".git");
            if (Directory.Exists(dotGit) || File.Exists(dotGit))
            {
                return true;
            }
        }

        return false;
    }

    private async Task AddGitEntriesAsync(string root, int maxDepth, Dictionary<string, FileEntry> entries, CancellationToken ct)
    {
        var listed = await git!.RunAsync(root, ["ls-files", "-z", "--cached", "--others", "--exclude-standard"], ct).ConfigureAwait(false);
        var ignored = await git.RunAsync(root, ["ls-files", "-z", "--others", "--ignored", "--exclude-standard", "--directory"], ct).ConfigureAwait(false);
        foreach (var path in Split(listed.StdOut))
        {
            AddPath(root, path, maxDepth, ignored: false, entries);
        }

        foreach (var path in Split(ignored.StdOut))
        {
            AddPath(root, path, maxDepth, ignored: true, entries);
        }
    }

    /// <summary>Поток <c>-z</c>: записи через NUL; пустые пропускаются. Каталоги у git — с «/» на конце.</summary>
    private static IEnumerable<string> Split(string output) =>
        output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(p => p.TrimEnd('/')).Where(p => p.Length > 0);

    /// <summary>
    /// Файл из списка → запись (если существует на диске: удалённый, но ещё в индексе, не показываем) + его каталоги до глубины.
    /// Свернувшийся проигнорированный каталог (<c>node_modules/</c> в списке <c>--directory</c>) приходит с <c>ignored</c> и
    /// существует сам по себе.
    /// </summary>
    private static void AddPath(string root, string path, int maxDepth, bool ignored, Dictionary<string, FileEntry> entries)
    {
        var segments = path.Split('/');
        var full = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
        var isDirectory = ignored && Directory.Exists(full) && !File.Exists(full);
        for (var i = 1; i < segments.Length && i <= maxDepth; i++)
        {
            var dirPath = string.Join('/', segments.Take(i));
            if (!entries.ContainsKey(dirPath))
            {
                var dir = Stat(root, dirPath, FileKind.Dir, ignored && isDirectory && i == segments.Length);
                if (dir is not null)
                {
                    entries[dirPath] = dir;
                }
            }
        }

        if (segments.Length > maxDepth)
        {
            return;
        }

        var entry = Stat(root, path, isDirectory ? FileKind.Dir : FileKind.File, ignored);
        if (entry is not null)
        {
            entries[path] = entry;
        }
    }

    /// <summary>Запись по диску: размер (файл), время изменения (UTC); нет на диске — null.</summary>
    private static FileEntry? Stat(string root, string path, FileKind kind, bool ignored)
    {
        var full = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
        if (kind == FileKind.File)
        {
            if (!File.Exists(full))
            {
                return null;
            }

            var info = new FileInfo(full);
            return new FileEntry(path, FileKind.File, info.Length, info.LastWriteTimeUtc, ignored);
        }

        if (!Directory.Exists(full))
        {
            return null;
        }

        return new FileEntry(path, FileKind.Dir, null, new DirectoryInfo(full).LastWriteTimeUtc, ignored);
    }
}
