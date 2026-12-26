using System.Globalization;
using Rharness.Protocol;
using Rharness.Supervisor.Files;

namespace Rharness.Supervisor.Git;

/// <summary><c>git/diff</c>: рабочая копия против индекса (или <c>staged</c> — индекс против HEAD), всех файлов или одного.</summary>
public sealed partial class GitMethods
{
    /// <summary>Потолок содержимого некоммитнутого файла, разворачиваемого в дифф «всё добавлено».</summary>
    public const int UntrackedDiffMaxBytes = 1024 * 1024;

    public async Task<GitDiffResult> DiffAsync(GitDiffParams parms, CancellationToken ct)
    {
        var root = PathGuard.RequireExistingRoot(parms.ProjectPath);
        var relative = OptionalPath(root, parms.Path);
        var context = Math.Clamp(parms.ContextLines ?? 3, 0, 1000);
        List<string> args = ["diff", .. PatchArguments, "-U" + context.ToString(CultureInfo.InvariantCulture)];
        if (parms.Staged)
        {
            args.Add("--cached");
        }

        AddPath(args, relative);
        var output = await git.RunAsync(root, args, ct).ConfigureAwait(false);
        EnsureSuccess(output, parms.ProjectPath, "diff");
        var parsed = UnifiedDiff.Parse(output.StdOut);
        if (parsed.Files.Length > 0 || parms.Staged || relative is null)
        {
            return new GitDiffResult(parsed.Files, parsed.Additions, parsed.Deletions, output.Truncated);
        }

        // пусто: либо нет правок, либо файл некоммитнутый — git diff его не показывает; как VS Code, отдаём «всё добавлено»
        var untracked = await UntrackedDiffAsync(root, relative, ct).ConfigureAwait(false);
        return untracked ?? new GitDiffResult([], 0, 0, false);
    }

    /// <summary>null — файл в индексе (или проигнорирован, или каталог): диффа нет. Бинарный — одна запись <c>binary</c> без хунков.</summary>
    private async Task<GitDiffResult?> UntrackedDiffAsync(string root, string relative, CancellationToken ct)
    {
        var full = PathGuard.Resolve(root, relative);
        if (Directory.Exists(full))
        {
            return null;
        }

        var listed = await git.RunAsync(root, ["ls-files", "--others", "--exclude-standard", "--", relative], ct).ConfigureAwait(false);
        EnsureSuccess(listed, root, "ls-files");
        if (listed.StdOut.Trim().Length == 0)
        {
            return null;
        }

        var read = await FileText.ReadAsync(full, relative, UntrackedDiffMaxBytes, ct).ConfigureAwait(false);
        if (read.Binary)
        {
            return new GitDiffResult([new FileDiff(null, relative, Binary: true, [])], 0, 0, false);
        }

        var lines = (read.Content ?? string.Empty).Split('\n');
        if (lines[^1].Length == 0)
        {
            lines = lines[..^1]; // завершающий перевод строки — не отдельная строка
        }

        var diffLines = lines.Select((text, i) => new DiffLine(DiffLineKind.Add, text.TrimEnd('\r'), null, i + 1)).ToArray();
        return new GitDiffResult([new FileDiff(null, relative, Binary: false, [new DiffHunk(0, 0, 1, diffLines.Length, diffLines)])], diffLines.Length, 0, read.Truncated);
    }
}
