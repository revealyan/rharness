using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Панель «Git» (R0.7b): открытие → status + branches + первая страница log; клик по Changes/Staged → diff (индекс↔копия или HEAD↔индекс);
/// «ещё» — страница по nextCursor; клик по коммиту → show (метаданные + файлы + дифф); -32021 «не репозиторий», -32020 «git не найден»;
/// files/changed с .git/index → обновление статуса; смена проекта — заново.</summary>
public class GitViewModelTests
{
    private const string Status =
        """{"branch":"main","upstream":"origin/main","ahead":1,"behind":2,"changes":[{"path":"src/App.cs","status":"modified","staged":false},{"path":"README.md","status":"added","staged":true},{"path":"notes.txt","status":"renamed","staged":true,"oldPath":"notes.md"},{"path":"new.cs","status":"untracked","staged":false},{"path":"src/App.cs","status":"modified","staged":true}]}""";

    private const string Diff =
        """{"files":[{"oldPath":"src/App.cs","newPath":"src/App.cs","binary":false,"hunks":[{"oldStart":2,"oldCount":2,"newStart":2,"newCount":2,"lines":[{"kind":"ctx","text":"using A;","oldNumber":2,"newNumber":2},{"kind":"del","text":"old();","oldNumber":3},{"kind":"add","text":"new();","newNumber":3},{"kind":"add","text":"more();","newNumber":4}]}]}],"additions":2,"deletions":1}""";

    private const string DiffNewFile =
        """{"files":[{"oldPath":null,"newPath":"README.md","binary":false,"hunks":[{"oldStart":0,"oldCount":0,"newStart":1,"newCount":1,"lines":[{"kind":"add","text":"# hello","newNumber":1}]}]}],"additions":1,"deletions":0}""";

    private const string LogPage1 =
        """{"commits":[{"hash":"a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0","shortHash":"a1b2c3d","parents":["b1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0"],"author":"Иван Ivanov <ivan@example.com>","authoredAt":"2026-12-27T10:00:00Z","subject":"Панель файлов","body":null,"stats":{"additions":12,"deletions":3,"files":2}},{"hash":"b1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0","shortHash":"b1b2c3d","parents":["c1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0","f1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0"],"author":"Olga <olga@example.com>","authoredAt":"2026-12-26T09:30:00Z","subject":"Merge branch 'dev'","body":"Тело коммита\nвторая строка","stats":{"additions":40,"deletions":2,"files":5}}],"nextCursor":"b1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0"}""";

    private const string LogPage2 =
        """{"commits":[{"hash":"c1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0","shortHash":"c1b2c3d","parents":[],"author":"Иван Ivanov <ivan@example.com>","authoredAt":"2026-12-25T08:00:00Z","subject":"init","body":null,"stats":{"additions":100,"deletions":0,"files":10}}],"nextCursor":null}""";

    private const string Branches =
        """{"current":"main","detached":false,"branches":[{"name":"dev","upstream":"origin/dev","ahead":0,"behind":0,"current":false,"tip":"d1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0","lastCommitAt":"2026-12-26T09:30:00Z","subject":"Merge branch 'dev'"},{"name":"main","upstream":"origin/main","ahead":1,"behind":2,"current":true,"tip":"a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0","lastCommitAt":"2026-12-27T10:00:00Z","subject":"Панель файлов"},{"name":"local-only","upstream":null,"ahead":null,"behind":null,"current":false,"tip":"e1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0","lastCommitAt":null,"subject":null}]}""";

    private const string Show =
        """{"commit":{"hash":"a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0","shortHash":"a1b2c3d","parents":["b1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0"],"author":"Иван Ivanov <ivan@example.com>","authoredAt":"2026-12-27T10:00:00Z","subject":"Панель файлов","body":null,"stats":{"additions":13,"deletions":1,"files":2}},"diff":{"files":[{"oldPath":"src/App.cs","newPath":"src/App.cs","binary":false,"hunks":[{"oldStart":2,"oldCount":1,"newStart":2,"newCount":1,"lines":[{"kind":"del","text":"old();","oldNumber":2},{"kind":"add","text":"new();","newNumber":2}]}]},{"oldPath":"logo.png","newPath":"logo.png","binary":true,"hunks":[]}],"additions":12,"deletions":1,"truncated":false}}""";

    [Fact]
    public async Task Открытие_СтатусСпискиВетки_ДиффПоКлику_ЛогСтраницами_Show()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.GitStatus, Status);
            s.On(Methods.GitBranches, Branches);
            s.On(Methods.GitDiff, request => PresentationTest.Params(request, ProtocolJson.Wire.GitDiffParams).Path == "README.md" ? FakeSupervisor.Ok(request, DiffNewFile) : FakeSupervisor.Ok(request, Diff));
            s.On(Methods.GitLog, request => PresentationTest.Params(request, ProtocolJson.Wire.GitLogParams).Cursor is null ? FakeSupervisor.Ok(request, LogPage1) : FakeSupervisor.Ok(request, LogPage2));
            s.On(Methods.GitShow, Show);
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var git = new GitViewModel(app.Client!, SynchronousDispatcher.Instance, () => "C:\\work\\app");
        Assert.False(git.IsReady); // до первого статуса — не «готов» (нет ветки)
        Assert.Null(git.Subtitle);

        git.Activate();
        await PresentationTest.UntilAsync(() => git.Commits.Count == 2 && git.Branches.Count == 3 && git.Changes.Count == 2);
        Assert.Equal(("main", "origin/main", 1, 2, "↑1 ↓2", "main"), (git.Branch, git.Upstream, git.Ahead, git.Behind, git.DivergenceText, git.UpstreamShort));
        Assert.Equal(["src/App.cs", "new.cs"], git.Changes.Select(change => change.Path).ToArray()); // не staged: modified + untracked
        Assert.Equal(["README.md", "notes.txt", "src/App.cs"], git.Staged.Select(change => change.Path).ToArray()); // staged: added, renamed, modified — тот же файл в обоих списках
        Assert.Equal(("M", "изменён"), (git.Changes[0].Letter, git.Changes[0].StatusText));
        Assert.Equal(("U", GitChangeTone.Added), (git.Changes[1].Letter, git.Changes[1].Tone));
        Assert.Equal(("A", "добавлен · в индексе"), (git.Staged[0].Letter, git.Staged[0].StatusText));
        Assert.Equal(("notes.md → notes.txt", "R"), (git.Staged[1].Name, git.Staged[1].Letter));
        Assert.Equal("main · 5 изменений", git.Subtitle);
        Assert.Equal(["dev", "main", "local-only"], git.Branches.Select(branch => branch.Name).ToArray());
        Assert.Equal(("main •", "↑1 ↓2"), (git.Branches[1].Display, git.Branches[1].DivergenceText));
        Assert.Equal(string.Empty, git.Branches[2].DivergenceText); // без upstream
        Assert.Equal("↑1 ↓2", git.Branches[1].DivergenceText);
        Assert.Equal(2, git.Commits.Count);
        Assert.True(git.HasMoreCommits);
        Assert.Equal(("a1b2c3d", "Иван Ivanov", "+12 −3 · 2 файла"), (git.Commits[0].ShortHash, git.Commits[0].AuthorName, git.Commits[0].Stats));
        // UTC 10:00 → локальная зона машины тестов (на CI — UTC, у владельца +3): считаем ожидание тем же переводом
        var authored = new DateTimeOffset(2026, 12, 27, 10, 0, 0, TimeSpan.Zero).ToLocalTime();
        Assert.Equal(authored.ToString("d MMM", Formatting.Culture).TrimEnd('.') + ", " + authored.ToString("HH:mm", Formatting.Culture), git.Commits[0].DateText);
        Assert.True(git.Commits[1].IsMerge);
        var log = PresentationTest.Params(supervisor.Request(Methods.GitLog), ProtocolJson.Wire.GitLogParams);
        Assert.Equal(("C:\\work\\app", 50), (log.ProjectPath, log.Limit));

        // клик по Changes — индекс↔рабочая копия; тот же FileDiff DTO, что fileEdit
        await git.OpenChangeAsync(git.Changes[0]);
        Assert.Same(git.Changes[0], git.SelectedChange);
        Assert.False(git.DiffIsStaged);
        var diffParams = PresentationTest.Params(supervisor.Request(Methods.GitDiff), ProtocolJson.Wire.GitDiffParams);
        Assert.Equal(("src/App.cs", false), (diffParams.Path, diffParams.Staged));
        Assert.NotNull(git.Diff);
        var file = Assert.Single(git.Diff!.Files);
        Assert.Equal(("src/App.cs", "+2 −1", false, string.Empty), (file.Path, file.Stats, file.IsNew, file.Badge));
        Assert.Equal(2, file.Diff.Hunks[0].Lines.Count(line => line.Kind == DiffLineKind.Add));
        Assert.Equal(("+2 −1", false), (git.Diff.Stats, git.Diff.Truncated));

        // клик по Staged — HEAD↔индекс
        await git.OpenChangeAsync(git.Staged[0]);
        Assert.True(git.DiffIsStaged);
        diffParams = PresentationTest.Params(supervisor.LastRequest(Methods.GitDiff), ProtocolJson.Wire.GitDiffParams);
        Assert.Equal(("README.md", true), (diffParams.Path, diffParams.Staged));
        file = Assert.Single(git.Diff!.Files);
        Assert.Equal(("README.md", "новый", "+1 −0"), (file.Path, file.Badge, file.Stats));

        await git.CloseDiffCommand.ExecuteAsync();
        Assert.Null(git.Diff);
        Assert.Null(git.SelectedChange); // закрыли дифф — выбор снят

        // «ещё» — вторая страница от nextCursor, дубликатов нет
        await git.LoadMoreAsync();
        Assert.Equal(3, git.Commits.Count);
        Assert.False(git.HasMoreCommits);
        var more = PresentationTest.Params(supervisor.LastRequest(Methods.GitLog), ProtocolJson.Wire.GitLogParams);
        Assert.Equal("b1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0", more.Cursor);

        // клик по коммиту — git/show: метаданные, родители, файлы (бинарный — без хунков), повторный клик — свернуть
        var commit = git.Commits[0];
        await git.OpenCommitAsync(commit);
        Assert.True(commit.IsExpanded);
        Assert.NotNull(commit.Detail);
        var showParams = PresentationTest.Params(supervisor.Request(Methods.GitShow), ProtocolJson.Wire.GitShowParams);
        Assert.Equal(("C:\\work\\app", "a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0"), (showParams.ProjectPath, showParams.Hash));
        Assert.Equal(2, commit.Detail!.Diff.Files.Count);
        Assert.Equal("бинарный", commit.Detail.Diff.Files[1].Badge);
        Assert.Equal(("+12 −1", "b1b2c3d"), (commit.Detail.Diff.Stats, commit.Detail.Parents));
        await git.OpenCommitAsync(commit);
        Assert.False(commit.IsExpanded);
        await git.OpenCommitAsync(commit); // снова — без нового запроса (тело уже есть)
        Assert.Equal(1, supervisor.Count(Methods.GitShow));

        // «Обновить» — статус и ветки заново; файл больше не изменён — дифф закрывается
        await git.OpenChangeAsync(git.Changes[1]);
        supervisor.On(Methods.GitStatus, """{"branch":"main","upstream":null,"ahead":0,"behind":0,"changes":[]}""");
        await git.RefreshAsync();
        await PresentationTest.UntilAsync(() => git.Changes.Count == 0 && git.Branches.Count == 3);
        Assert.Equal(2, supervisor.Count(Methods.GitStatus));
        Assert.Null(git.Diff); // new.cs исчез из изменений
        Assert.Null(git.SelectedChange);
        Assert.Equal("main", git.Subtitle);
    }

    [Fact]
    public async Task НеРепозиторий_GitНеНайден_ИзмененияИндекса_СменаПроекта()
    {
        var state = "ok";
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.GitStatus, request => state switch
            {
                "norepo" => FakeSupervisor.Fail(request, (int)RpcErrorCode.NotARepository, "not a git repository", """{"reason":"notARepository","projectPath":"C:\\work\\plain"}"""),
                "nogit" => FakeSupervisor.Fail(request, (int)RpcErrorCode.GitNotFound, "git not found", """{"reason":"gitNotFound"}"""),
                _ => FakeSupervisor.Ok(request, Status),
            });
            s.On(Methods.GitBranches, Branches);
            s.On(Methods.GitLog, LogPage1);
            s.On(Methods.GitDiff, Diff);
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var path = "C:\\work\\plain";
        var git = new GitViewModel(app.Client!, SynchronousDispatcher.Instance, () => path);

        state = "norepo";
        git.Activate();
        await PresentationTest.UntilAsync(() => git.NotRepository);
        Assert.Equal("Это не репозиторий", git.Notice);
        Assert.False(git.IsReady);
        Assert.Null(git.Subtitle);
        Assert.Empty(git.Changes);

        state = "nogit";
        await git.RefreshAsync();
        await PresentationTest.UntilAsync(() => git.GitNotFound);
        Assert.Equal("git не найден — установите Git", git.Notice);
        Assert.False(git.NotRepository);

        // изменился проект — всё заново: теперь репозиторий
        state = "ok";
        path = "C:\\work\\app";
        git.Rebind();
        await PresentationTest.UntilAsync(() => git.Changes.Count == 2 && git.Commits.Count == 2);
        Assert.True(git.IsReady);
        Assert.Equal("main", git.Branch);

        // files/changed с .git/index — статус обновляется; обычный файл — нет
        await git.OpenChangeAsync(git.Changes[0]);
        var statusCount = supervisor.Count(Methods.GitStatus);
        supervisor.Notify(Methods.FilesChanged, """{"projectPath":"C:\\work\\app","paths":["src/App.cs"]}""");
        await Task.Delay(50, PresentationTest.Ct);
        Assert.Equal(statusCount, supervisor.Count(Methods.GitStatus));
        supervisor.Notify(Methods.FilesChanged, """{"projectPath":"C:\\work\\app","paths":[".git/index","src/App.cs"]}""");
        await PresentationTest.UntilAsync(() => supervisor.Count(Methods.GitStatus) == statusCount + 1);
        supervisor.Notify(Methods.FilesChanged, """{"projectPath":"C:\\other","paths":[".git/HEAD"]}"""); // чужой проект
        await Task.Delay(50, PresentationTest.Ct);
        Assert.Equal(statusCount + 1, supervisor.Count(Methods.GitStatus));

        git.Deactivate(); // скрыли — больше не реагирует
        supervisor.Notify(Methods.FilesChanged, """{"projectPath":"C:\\work\\app","paths":[".git/refs/heads/main"]}""");
        await Task.Delay(50, PresentationTest.Ct);
        Assert.Equal(statusCount + 1, supervisor.Count(Methods.GitStatus));
    }

    [Fact]
    public async Task ОшибкиДиффаИЛога_Строкой()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.GitStatus, Status);
            s.On(Methods.GitBranches, Branches);
            s.On(Methods.GitLog, request => FakeSupervisor.Fail(request, (int)RpcErrorCode.GitFailed, "git failed", """{"args":["log"],"exitCode":128,"stderr":"fatal: bad object"}"""));
            s.On(Methods.GitDiff, request => FakeSupervisor.Fail(request, (int)RpcErrorCode.GitFailed, "git failed", """{"args":["diff"],"exitCode":128,"stderr":"fatal: bad file"}"""));
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var git = new GitViewModel(app.Client!, SynchronousDispatcher.Instance, () => "C:\\work\\app");
        git.Activate();
        await PresentationTest.UntilAsync(() => git.Changes.Count == 2);
        await git.OpenChangeAsync(git.Changes[0]);
        await PresentationTest.UntilAsync(() => git.DiffError.Length > 0);
        Assert.Null(git.Diff);
        Assert.Equal("Ошибка супервизора (-32024).", git.DiffError); // stderr git — в лог, человек видит код

        await PresentationTest.UntilAsync(() => git.HistoryError.Length > 0);
        Assert.Empty(git.Commits);
        Assert.False(git.HasMoreCommits);
        Assert.False(git.IsLoading);
    }
}
