using System.Globalization;
using Rharness.Protocol;
using Rharness.Supervisor.Files;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Git;

/// <summary>
/// Обработчики <c>git/*</c> (docs/protocol.md, раздел 11): статус, дифф до коммита, история, коммит с диффом, ветки.
/// Все команды — только чтение (<c>GIT_OPTIONAL_LOCKS=0</c>, без fetch). Папка не в репозитории → -32021; git сломался или
/// не успел → -32024 с его stderr. Хеши (<c>cursor</c>, <c>hash</c>) проверяются на вид — в аргументы git нельзя пропустить
/// своё <c>--option</c>.
/// </summary>
public sealed partial class GitMethods(GitRunner git)
{
    public const int DefaultLogLimit = 50;

    public const int MaxLogLimit = 1000;

    public static readonly string[] PatchArguments = ["--no-color", "--no-ext-diff", "--no-textconv", "--relative", "--src-prefix=a/", "--dst-prefix=b/"];

    public async Task<GitStatusResult> StatusAsync(GitStatusParams parms, CancellationToken ct)
    {
        var root = PathGuard.RequireExistingRoot(parms.ProjectPath);
        var prefix = await PrefixAsync(root, parms.ProjectPath, ct).ConfigureAwait(false);
        var output = await git.RunAsync(root, ["status", "--porcelain=v1", "-z", "-b"], ct).ConfigureAwait(false);
        EnsureSuccess(output, parms.ProjectPath, "status");
        return GitStatusParser.Parse(output.StdOut, prefix);
    }

    public async Task<GitLogResult> LogAsync(GitLogParams parms, CancellationToken ct)
    {
        var root = PathGuard.RequireExistingRoot(parms.ProjectPath);
        var path = OptionalPath(root, parms.Path);
        var limit = Math.Clamp(parms.Limit ?? DefaultLogLimit, 1, MaxLogLimit);
        var args = Args("log", "--diff-merges=first-parent", "--numstat", "-z", "--format=" + GitLogParser.Format,
            "-n", limit.ToString(CultureInfo.InvariantCulture));
        if (parms.Cursor is { } cursor)
        {
            RequireRevision(cursor, "cursor");
            args.Add(cursor + "^@"); // страница старше курсора: все родители курсора и их предки (диапазон «cursor..HEAD» — наоборот, уже показанное)
        }

        AddPath(args, path);
        var output = await git.RunAsync(root, args, ct).ConfigureAwait(false);
        if (output.ExitCode != 0 && output.StdErr.Contains("does not have any commits", StringComparison.Ordinal))
        {
            return new GitLogResult([], null); // свежий репозиторий без коммитов — не ошибка
        }

        EnsureSuccess(output, parms.ProjectPath, "log");
        var commits = GitLogParser.Parse(output.StdOut);
        // страница заполнена и последний коммит не корневой — есть что листать дальше
        var next = commits.Length == limit && commits[^1].Parents.Length > 0 ? commits[^1].Hash : null;
        return new GitLogResult(commits, next);
    }

    public async Task<GitShowResult> ShowAsync(GitShowParams parms, CancellationToken ct)
    {
        var root = PathGuard.RequireExistingRoot(parms.ProjectPath);
        var path = OptionalPath(root, parms.Path);
        RequireRevision(parms.Hash, "hash");

        var meta = await git.RunAsync(root, Args("show", "--no-color", "--diff-merges=first-parent", "--numstat", "-z", "--format=" + GitLogParser.Format, parms.Hash), ct).ConfigureAwait(false);
        EnsureSuccess(meta, parms.ProjectPath, "show");
        var commit = GitLogParser.Parse(meta.StdOut).FirstOrDefault() ?? throw GitErrors.Failed("show", meta.ExitCode, meta.StdErr);
        // дифф к первому родителю (для корневого коммита --root показывает всё как добавленное); хеш в первой строке вывода парсер игнорирует
        List<string> patchArgs = ["diff-tree", "--root", "-r", "-p", .. PatchArguments, "-U3", "--diff-merges=first-parent", parms.Hash];
        AddPath(patchArgs, path);
        var patch = await git.RunAsync(root, patchArgs, ct).ConfigureAwait(false);
        EnsureSuccess(patch, parms.ProjectPath, "show");
        var parsed = UnifiedDiff.Parse(patch.StdOut);
        return new GitShowResult(commit, new GitDiffResult(parsed.Files, parsed.Additions, parsed.Deletions, patch.Truncated));
    }

    public async Task<GitBranchesResult> BranchesAsync(GitBranchesParams parms, CancellationToken ct)
    {
        var root = PathGuard.RequireExistingRoot(parms.ProjectPath);
        const string format = "%(refname:short)%00%(upstream:short)%00%(upstream:track)%00%(objectname:short)%00%(committerdate:iso8601-strict)%00%(contents:subject)";
        var output = await git.RunAsync(root, Args("for-each-ref", "--format=" + format, "refs/heads"), ct).ConfigureAwait(false);
        EnsureSuccess(output, parms.ProjectPath, "branches");
        var head = await git.RunAsync(root, ["symbolic-ref", "--quiet", "--short", "HEAD"], ct).ConfigureAwait(false);
        var detached = head.ExitCode != 0; // exit 1 — HEAD не на ветке
        var branches = output.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(ParseBranch).ToArray();
        var current = detached ? "HEAD" : head.StdOut.Trim();
        return new GitBranchesResult(current, detached, branches.Select(b => b with { Current = !detached && b.Name == current }).ToArray());
    }

    private static BranchInfo ParseBranch(string line)
    {
        var f = line.Split('\0');
        var upstream = f.Length > 1 && f[1].Length > 0 ? f[1] : null;
        var (ahead, behind) = Track(upstream, f.Length > 2 ? f[2] : string.Empty);
        return new BranchInfo(
            f[0],
            upstream,
            ahead,
            behind,
            Current: false,
            Tip: f.Length > 3 ? f[3] : string.Empty,
            LastCommitAt: f.Length > 4 && f[4].Length > 0 ? DateTimeOffset.Parse(f[4], CultureInfo.InvariantCulture).UtcDateTime : null,
            Subject: f.Length > 5 && f[5].Length > 0 ? f[5] : null);
    }

    /// <summary>
    /// Расхождение с upstream: upstream нет — (null, null); <c>[ahead 1, behind 2]</c> · <c>[ahead 1]</c> — числа (не названное — 0);
    /// пусто при живом upstream — в синхроне, (0, 0); <c>[gone]</c> — upstream настроен, но ссылки в репозитории уже нет, (null, null).
    /// </summary>
    private static (int? Ahead, int? Behind) Track(string? upstream, string track)
    {
        if (upstream is null || track.Contains("gone", StringComparison.Ordinal))
        {
            return (null, null);
        }

        var ahead = 0;
        var behind = 0;
        foreach (var part in track.Trim('[', ']').Split(", ", StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.StartsWith("ahead ", StringComparison.Ordinal))
            {
                ahead = int.Parse(part[6..], CultureInfo.InvariantCulture);
            }
            else if (part.StartsWith("behind ", StringComparison.Ordinal))
            {
                behind = int.Parse(part[7..], CultureInfo.InvariantCulture);
            }
        }

        return (ahead, behind);
    }

    /// <summary>Каталог проекта внутри репозитория (<c>src/</c> от корня репозитория) или пусто; не репозиторий → -32021.</summary>
    private async Task<string> PrefixAsync(string root, string projectPath, CancellationToken ct)
    {
        var output = await git.RunAsync(root, ["rev-parse", "--show-prefix"], ct).ConfigureAwait(false);
        EnsureSuccess(output, projectPath, "rev-parse");
        return output.StdOut.TrimEnd('\n').Replace('\\', '/');
    }

    private static string? OptionalPath(string root, string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        var full = PathGuard.Resolve(root, path);
        return PathGuard.Relative(root, full);
    }

    private static void RequireRevision(string? value, string field)
    {
        if (!GitLogParser.IsRevision(FileErrors.Require(value, field)))
        {
            throw new RpcException(RpcErrorCode.InvalidParams, "Invalid params",
                FileErrors.Data(("field", field), ("reason", "invalid"), (field, value)));
        }
    }

    private static List<string> Args(string command, params string[] parts) => [command, .. parts];

    private static void AddPath(List<string> args, string? path)
    {
        if (path is not null)
        {
            args.AddRange(["--", path]);
        }
    }

    private static void EnsureSuccess(GitOutput output, string projectPath, string command)
    {
        if (GitErrors.IsNotARepository(output))
        {
            throw GitErrors.NotARepository(projectPath);
        }

        if (output.ExitCode != 0)
        {
            throw GitErrors.Failed(command, output.ExitCode, output.StdErr.Length > 2000 ? output.StdErr[^2000..] : output.StdErr, output.Truncated);
        }
    }
}
