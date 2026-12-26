using System.Text.Json.Nodes;
using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Files;
using Rharness.Supervisor.Env;
using Rharness.Supervisor.Git;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Tests.Files;

namespace Rharness.Supervisor.Tests.Git;

/// <summary>Методы git/* на настоящем git во временном репозитории: статус (M/A/D/R, staged, ?), дифф по файлу/staged/некоммитнутый, лог с курсором и путём, show (корневой, слияние), ветки с upstream, отделённый HEAD.</summary>
public class GitMethodsTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Статус_ИзмененияПоВидам_StagedИUnstaged()
    {
        using var repo = new TempRepo();
        repo.Init();
        repo.File("a.txt", "1\n2\n3\n");
        repo.File("del.txt", "x\n");
        repo.File("r1.txt", "l1\nl2\nl3\nl4\nl5\n");
        repo.Bytes("bin.dat", [0, 1, 2]);
        repo.Commit("base");
        var methods = repo.Methods();

        repo.File("a.txt", "1\n2 changed\n3\n");
        repo.File("new.txt", "n\n");
        repo.Git("add", "new.txt");
        repo.Git("rm", "-q", "del.txt");
        repo.Git("mv", "r1.txt", "r2.txt");
        repo.File("r2.txt", "l1\nl2 changed\nl3\nl4\nl5\n");
        repo.File("untracked.txt", "u\n");

        var status = await methods.StatusAsync(new GitStatusParams(repo.Root), Ct);

        Assert.Equal(("main", (string?)null, 0, 0), (status.Branch, status.Upstream, status.Ahead, status.Behind));
        Assert.Equal(
            [
                ("a.txt", FileStatus.Modified, false, (string?)null),
                ("del.txt", FileStatus.Deleted, true, null),
                ("new.txt", FileStatus.Added, true, null),
                ("r2.txt", FileStatus.Renamed, true, "r1.txt"),
                ("r2.txt", FileStatus.Modified, false, null), // переименован в индексе, а потом правлен на диске
                ("untracked.txt", FileStatus.Untracked, false, null),
            ],
            status.Changes.Select(c => (c.Path, c.Status, c.Staged, c.OldPath)));
        Assert.Equal(" M a.txt\nD  del.txt\nA  new.txt\nRM r1.txt -> r2.txt\n?? untracked.txt\n", repo.Git("status", "--porcelain=v1")); // сверка с самим git
    }

    [Fact]
    public async Task Дифф_ПоФайлу_Staged_Всё_Некоммитнутый_Бинарный()
    {
        using var repo = new TempRepo();
        repo.Init();
        repo.File("a.txt", "1\n2\n3\n");
        repo.File("keep.txt", "k\n");
        repo.Commit("base");
        var methods = repo.Methods();
        repo.File("a.txt", "1\n2 changed\n3\n");
        repo.File("new.txt", "one\ntwo\n");
        repo.Git("add", "new.txt");
        repo.File("untracked.txt", "u1\nu2\nu3\n");
        repo.Bytes("image.bin", [0x89, 0x50, 0x00, 0x01]);

        var byFile = await methods.DiffAsync(new GitDiffParams(repo.Root, "a.txt"), Ct);
        var file = Assert.Single(byFile.Files);
        Assert.Equal(("a.txt", "a.txt", false), (file.OldPath, file.NewPath, file.Binary));
        var hunk = Assert.Single(file.Hunks);
        Assert.Equal((1, 3, 1, 3), (hunk.OldStart, hunk.OldCount, hunk.NewStart, hunk.NewCount)); // файл из трёх строк — хунок целиком
        Assert.Equal([("ctx", "1"), ("del", "2"), ("add", "2 changed"), ("ctx", "3")], hunk.Lines.Select(l => (l.Kind.ToString().ToLowerInvariant(), l.Text)));
        Assert.Equal((1, 1, false), (byFile.Additions, byFile.Deletions, byFile.Truncated));

        var tight = await methods.DiffAsync(new GitDiffParams(repo.Root, "a.txt", ContextLines: 0), Ct);
        Assert.Equal([("del", "2"), ("add", "2 changed")], tight.Files[0].Hunks[0].Lines.Select(l => (l.Kind.ToString().ToLowerInvariant(), l.Text)));

        var staged = await methods.DiffAsync(new GitDiffParams(repo.Root, Staged: true), Ct);
        var added = Assert.Single(staged.Files);
        Assert.Equal(((string?)null, "new.txt", 2), (added.OldPath, added.NewPath, added.Hunks[0].Lines.Length));
        Assert.Equal(1, added.Hunks[0].Lines[0].NewNumber); // нумерация новых строк с 1

        var all = await methods.DiffAsync(new GitDiffParams(repo.Root), Ct);
        Assert.Equal(["a.txt"], all.Files.Select(f => f.NewPath)); // new.txt в индексе, untracked git не видит

        var untracked = await methods.DiffAsync(new GitDiffParams(repo.Root, "untracked.txt"), Ct);
        var whole = Assert.Single(untracked.Files);
        Assert.Equal(((string?)null, "untracked.txt", 3), (whole.OldPath, whole.NewPath, whole.Hunks[0].Lines.Length));
        Assert.Equal([(DiffLineKind.Add, "u1", 1), (DiffLineKind.Add, "u3", 3)], [(whole.Hunks[0].Lines[0].Kind, whole.Hunks[0].Lines[0].Text, whole.Hunks[0].Lines[0].NewNumber!.Value), (whole.Hunks[0].Lines[2].Kind, whole.Hunks[0].Lines[2].Text, whole.Hunks[0].Lines[2].NewNumber!.Value)]);

        var binary = await methods.DiffAsync(new GitDiffParams(repo.Root, "image.bin"), Ct);
        Assert.True(Assert.Single(binary.Files).Binary);

        var clean = await methods.DiffAsync(new GitDiffParams(repo.Root, "keep.txt"), Ct);
        Assert.Empty(clean.Files);
    }

    [Fact]
    public async Task Лог_ЛимитКурсор_Путь_ПустойРепозиторий()
    {
        using var repo = new TempRepo();
        repo.Init();
        var methods = repo.Methods();
        var empty = await methods.LogAsync(new GitLogParams(repo.Root), Ct);
        Assert.Empty(empty.Commits);

        repo.File("first.txt", "1\n");
        var first = repo.Commit("first", "тело\nкоммита");
        repo.File("second.txt", "2\n");
        var second = repo.Commit("second");
        repo.File("third.txt", "3\n");
        var third = repo.Commit("third");

        var page = await methods.LogAsync(new GitLogParams(repo.Root, Limit: 2), Ct);
        Assert.Equal([third, second], page.Commits.Select(c => c.Hash));
        Assert.Equal(second, page.NextCursor);
        Assert.Equal(("third", 1, 0, 1), (page.Commits[0].Subject, page.Commits[0].Stats.Additions, page.Commits[0].Stats.Deletions, page.Commits[0].Stats.Files));
        Assert.Equal("Тест", page.Commits[0].Author);
        Assert.Equal(DateTimeKind.Utc, page.Commits[0].AuthoredAt.Kind);

        var rest = await methods.LogAsync(new GitLogParams(repo.Root, Limit: 2, Cursor: page.NextCursor), Ct);
        Assert.Equal([first], rest.Commits.Select(c => c.Hash));
        Assert.Null(rest.NextCursor);
        Assert.Equal("тело\nкоммита", rest.Commits[0].Body);

        var byPath = await methods.LogAsync(new GitLogParams(repo.Root, Path: "first.txt"), Ct);
        Assert.Equal([first], byPath.Commits.Select(c => c.Hash));

        var all = await methods.LogAsync(new GitLogParams(repo.Root), Ct);
        Assert.Equal(3, all.Commits.Length);
        Assert.Null(all.NextCursor); // меньше лимита — страницы кончились

        var full = await methods.LogAsync(new GitLogParams(repo.Root, Limit: 3), Ct);
        Assert.Null(full.NextCursor); // страница заполнена, но последний коммит — корневой: дальше истории нет

        var beyond = await methods.LogAsync(new GitLogParams(repo.Root, Limit: 2, Cursor: first), Ct);
        Assert.Empty(beyond.Commits); // курсор — корневой коммит: родителей нет, пустая страница, не ошибка
        Assert.Null(beyond.NextCursor);
    }

    [Fact]
    public async Task Show_КорневойКоммитВсёДобавлено_СлияниеКПервомуРодителю()
    {
        using var repo = new TempRepo();
        repo.Init();
        repo.File("a.txt", "1\n");
        var root = repo.Commit("root");
        repo.File("b.txt", "b\n");
        var second = repo.Commit("second");
        repo.Git("checkout", "-q", "-b", "feat", root);
        repo.File("feat.txt", "f\n");
        repo.Commit("feat");
        repo.Git("checkout", "-q", "main");
        repo.Git("merge", "-q", "--no-ff", "feat", "-m", "merge feat");
        var merge = repo.Git("rev-parse", "HEAD").Trim();
        var methods = repo.Methods();

        var rootShow = await methods.ShowAsync(new GitShowParams(repo.Root, root), Ct);
        Assert.Equal(("root", 1, 1, 0, 1), (rootShow.Commit.Subject, rootShow.Commit.Stats.Additions, rootShow.Diff.Additions, rootShow.Diff.Deletions, rootShow.Diff.Files.Length));
        Assert.Equal(((string?)null, "a.txt"), (rootShow.Diff.Files[0].OldPath, rootShow.Diff.Files[0].NewPath));

        var mergeShow = await methods.ShowAsync(new GitShowParams(repo.Root, merge), Ct);
        Assert.Equal([second, repo.Git("rev-parse", "feat").Trim()], mergeShow.Commit.Parents);
        Assert.Equal(["feat.txt"], mergeShow.Diff.Files.Select(f => f.NewPath)); // дифф к первому родителю, не combined
        Assert.Equal((1, 0, 1), (mergeShow.Commit.Stats.Additions, mergeShow.Commit.Stats.Deletions, mergeShow.Commit.Stats.Files));

        var narrowed = await methods.ShowAsync(new GitShowParams(repo.Root, second, "a.txt"), Ct);
        Assert.Empty(narrowed.Diff.Files); // second трогал только b.txt
    }

    [Fact]
    public async Task Ветки_ТекущаяUpstreamAhead_ОтделённыйHead()
    {
        using var repo = new TempRepo();
        repo.Init();
        repo.File("a.txt", "1\n");
        repo.Commit("one");
        repo.Git("update-ref", "refs/remotes/origin/main", "HEAD");
        // чтобы git считал origin/main remote-tracking веткой, remote должен знать свой fetch-refspec
        repo.Git("config", "remote.origin.url", "https://example.com/invalid.git");
        repo.Git("config", "remote.origin.fetch", "+refs/heads/*:refs/remotes/origin/*");
        repo.Git("branch", "--set-upstream-to=origin/main", "main");
        repo.File("b.txt", "2\n");
        repo.Commit("two");
        repo.Git("branch", "feature");
        var methods = repo.Methods();

        var branches = await methods.BranchesAsync(new GitBranchesParams(repo.Root), Ct);

        Assert.Equal(("main", false), (branches.Current, branches.Detached));
        Assert.Equal(["feature", "main"], branches.Branches.Select(b => b.Name));
        var main = branches.Branches[1];
        Assert.Equal(("origin/main", 1, 0, true, "two"), (main.Upstream, main.Ahead, main.Behind, main.Current, main.Subject));
        Assert.NotNull(main.Tip);
        Assert.NotNull(main.LastCommitAt);
        var feature = branches.Branches[0];
        Assert.Equal(((string?)null, (int?)null, false, "two"), (feature.Upstream, feature.Ahead, feature.Current, feature.Subject)); // ветка создана после «two»

        var status = await methods.StatusAsync(new GitStatusParams(repo.Root), Ct);
        Assert.Equal(("main", "origin/main", 1, 0), (status.Branch, status.Upstream, status.Ahead, status.Behind));

        repo.Git("checkout", "-q", "--detach", "HEAD");
        var detached = await methods.BranchesAsync(new GitBranchesParams(repo.Root), Ct);
        Assert.Equal(("HEAD", true), (detached.Current, detached.Detached));
        Assert.DoesNotContain(detached.Branches, b => b.Current);
        Assert.Equal("HEAD", (await methods.StatusAsync(new GitStatusParams(repo.Root), Ct)).Branch);

        repo.Git("update-ref", "-d", "refs/remotes/origin/main"); // upstream настроен, но ссылки больше нет
        var gone = (await methods.BranchesAsync(new GitBranchesParams(repo.Root), Ct)).Branches.Single(b => b.Name == "main");
        Assert.Equal(("origin/main", (int?)null, (int?)null), (gone.Upstream, gone.Ahead, gone.Behind));
    }

    [Fact]
    public async Task Ошибки_НеРепозиторий_GitNotFound_НеверныйХеш_НеверныйКурсор_НеверныйПуть()
    {
        using var plain = new TempProject("rharness-plain");
        var gitExe = new PathToolLocator(new SystemEnvironmentProvider(), new SystemFileSystem()).Find("git")!;
        var methods = new GitMethods(new GitRunner(() => gitExe, new SystemProcessLauncher()));

        var notRepo = await Assert.ThrowsAsync<RpcException>(() => methods.StatusAsync(new GitStatusParams(plain.Root), Ct));
        Assert.Equal((int)RpcErrorCode.NotARepository, notRepo.Error.Code);
        Assert.Equal(Data(("reason", "notARepository"), ("projectPath", plain.Root)), notRepo.Error.Data!.Value.GetRawText());

        var noGit = new GitMethods(new GitRunner(() => null, new FakeGitLauncher()));
        Assert.Equal((int)RpcErrorCode.GitNotFound, (await Assert.ThrowsAsync<RpcException>(() => noGit.StatusAsync(new GitStatusParams(plain.Root), Ct))).Error.Code);

        using var repo = new TempRepo();
        repo.Init();
        repo.File("a.txt", "1\n");
        var real = repo.Methods();
        var badHash = await Assert.ThrowsAsync<RpcException>(() => real.ShowAsync(new GitShowParams(repo.Root, "deadbeef"), Ct));
        Assert.Equal((int)RpcErrorCode.GitFailed, badHash.Error.Code);
        var data = JsonNode.Parse(badHash.Error.Data!.Value.GetRawText())!;
        Assert.Equal(128, (int)data["exitCode"]!);
        Assert.Contains("deadbeef", data["stderr"]!.ToString());

        var badCursor = await Assert.ThrowsAsync<RpcException>(() => real.LogAsync(new GitLogParams(repo.Root, Cursor: "--output=hack"), Ct));
        Assert.Equal((int)RpcErrorCode.InvalidParams, badCursor.Error.Code);
        Assert.Equal(Data(("field", "cursor"), ("reason", "invalid"), ("cursor", "--output=hack")), badCursor.Error.Data!.Value.GetRawText());

        var outside = await Assert.ThrowsAsync<RpcException>(() => real.DiffAsync(new GitDiffParams(repo.Root, Path: "..\\..\\x"), Ct));
        Assert.Equal((int)RpcErrorCode.InvalidParams, outside.Error.Code);
    }

    private static string Data(params (string Name, string Value)[] fields)
    {
        var obj = new JsonObject();
        foreach (var (name, value) in fields)
        {
            obj[name] = value;
        }

        return obj.ToJsonString();
    }
}
