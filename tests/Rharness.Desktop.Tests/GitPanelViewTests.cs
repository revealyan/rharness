using Avalonia;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Панель «Git» в dock (R0.7b, features 3.6): «+» включает → git/status + git/branches + git/log; Changes / «В индексе», клик по файлу →
/// дифф тем же DiffView (зелёный +, красный −, номера строк), история → клик по коммиту разворачивает тело (git/show), «ещё» — вторая страница;
/// «Это не репозиторий» — притушено.</summary>
public sealed class GitPanelViewTests : HeadlessTest
{
    public const string Status =
        """{"branch":"main","upstream":"origin/main","ahead":1,"behind":2,"changes":[{"path":"src/App.cs","status":"modified","staged":false},{"path":"README.md","status":"added","staged":true},{"path":"notes.txt","status":"renamed","staged":true,"oldPath":"notes.md"},{"path":"new.cs","status":"untracked","staged":false}]}""";

    public const string Diff =
        """{"files":[{"oldPath":"src/App.cs","newPath":"src/App.cs","binary":false,"hunks":[{"oldStart":2,"oldCount":2,"newStart":2,"newCount":2,"lines":[{"kind":"ctx","text":"using A;","oldNumber":2,"newNumber":2},{"kind":"del","text":"old();","oldNumber":3},{"kind":"add","text":"new();","newNumber":3},{"kind":"add","text":"more();","newNumber":4}]}]}],"additions":2,"deletions":1}""";

    public const string DiffNewFile =
        """{"files":[{"oldPath":null,"newPath":"README.md","binary":false,"hunks":[{"oldStart":0,"oldCount":0,"newStart":1,"newCount":1,"lines":[{"kind":"add","text":"# hello","newNumber":1}]}]}],"additions":1,"deletions":0}""";

    public const string LogPage1 =
        """{"commits":[{"hash":"a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0","shortHash":"a1b2c3d","parents":["b1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0"],"author":"Иван Ivanov <ivan@example.com>","authoredAt":"2026-12-27T10:00:00Z","subject":"Панель файлов","body":null,"stats":{"additions":12,"deletions":3,"files":2}},{"hash":"b1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0","shortHash":"b1b2c3d","parents":["c1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0","f1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0"],"author":"Olga <olga@example.com>","authoredAt":"2026-12-26T09:30:00Z","subject":"Merge branch 'dev'","body":null,"stats":{"additions":40,"deletions":2,"files":5}}],"nextCursor":"b1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0"}""";

    public const string LogPage2 =
        """{"commits":[{"hash":"c1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0","shortHash":"c1b2c3d","parents":[],"author":"Иван Ivanov <ivan@example.com>","authoredAt":"2026-12-25T08:00:00Z","subject":"init","body":null,"stats":{"additions":100,"deletions":0,"files":10}}],"nextCursor":null}""";

    public const string Branches =
        """{"current":"main","detached":false,"branches":[{"name":"dev","upstream":"origin/dev","ahead":0,"behind":0,"current":false,"tip":"d1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0","lastCommitAt":"2026-12-26T09:30:00Z","subject":"Merge"},{"name":"main","upstream":"origin/main","ahead":1,"behind":2,"current":true,"tip":"a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0","lastCommitAt":"2026-12-27T10:00:00Z","subject":"Панель файлов"}]}""";

    public const string Show =
        """{"commit":{"hash":"a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0","shortHash":"a1b2c3d","parents":["b1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0"],"author":"Иван Ivanov <ivan@example.com>","authoredAt":"2026-12-27T10:00:00Z","subject":"Панель файлов","body":"Дерево и просмотр файла","stats":{"additions":13,"deletions":1,"files":2}},"diff":{"files":[{"oldPath":"src/App.cs","newPath":"src/App.cs","binary":false,"hunks":[{"oldStart":2,"oldCount":1,"newStart":2,"newCount":1,"lines":[{"kind":"del","text":"old();","oldNumber":2},{"kind":"add","text":"new();","newNumber":2}]}]},{"oldPath":"logo.png","newPath":"logo.png","binary":true,"hunks":[]}],"additions":12,"deletions":1,"truncated":false}}""";

    private static RpcMessage Ok(RpcMessage request, string json) => RpcMessage.Success(request.Id!.Value, JsonDocument.Parse(json).RootElement.Clone());

    [Fact]
    public async Task Git_panel_shows_status_changes_staged_diff_history_and_more()
    {
        var supervisor = SessionScenario.Supervisor(fake =>
        {
            fake.On(Methods.GitStatus, request => Ok(request, Status));
            fake.On(Methods.GitBranches, request => Ok(request, Branches));
            fake.On(Methods.GitDiff, request => Ok(request, DiffOf(request).Path == "README.md" ? DiffNewFile : Diff));
            fake.On(Methods.GitLog, request => Ok(request, Log(request).Cursor is null ? LogPage1 : LogPage2));
            fake.On(Methods.GitShow, request => Ok(request, Show));
        });
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            var dock = app.Shell!.Dock;
            var git = session.Panels.Git;
            dock.Show("git"); // «+ Панель → Git»
            dock.Move("git", "changes"); // наверх колонки — для кадров диффа и истории
            window.UpdateLayout();
            await Ui.UntilAsync(() => git.Commits.Count == 2 && git.Branches.Count == 2 && git.Changes.Count == 2);
            window.UpdateLayout();
            var view = window.Find<GitPanelView>()!;
            Assert.True(view.IsEffectivelyVisible);
            Assert.Equal("main · 4 изменения", dock.Panel("git")!.Subtitle); // Changes 2 + Staged 2 — подзаголовок шапки
            Assert.NotNull(view.VisibleText("main")); // ветка
            Assert.NotNull(view.VisibleText("↑1 ↓2")); // расхождение с upstream
            Assert.NotNull(view.VisibleText("Изменения"));
            Assert.NotNull(view.VisibleText("В индексе"));
            Assert.NotNull(view.VisibleText("App.cs")); // только имя — путь в подсказке
            Assert.NotNull(view.VisibleText("notes.md → notes.txt"));
            Assert.NotNull(view.VisibleText("M")); // буквы статуса
            Assert.NotNull(view.VisibleText("U"));
            Assert.Equal(Color.Parse("#7be394"), ((ISolidColorBrush)Letter(view, "U").Foreground!).Color); // новый — зелёным
            Assert.Null(view.VisibleText("Чисто — нет ни изменений, ни staged"));
            var combo = view.Find<ComboBox>()!;
            Assert.Equal("main •", ((GitBranchViewModel)combo.SelectedItem!).Display); // селект веток — текущая
            Assert.NotNull(view.VisibleText("Панель файлов")); // история
            Assert.NotNull(view.VisibleText("Иван Ivanov"));
            Assert.NotNull(view.VisibleText("+12 −3 · 2 файла"));
            Assert.NotNull(view.VisibleText("ещё"));
            window.Snapshot("r07-git");

            window.Click(Row(view, "App.cs", staged: false)); // Changes → индекс ↔ рабочая копия (имя без каталога, путь — в подсказке)
            await Ui.UntilAsync(() => git.Diff is not null);
            window.UpdateLayout();
            Assert.NotNull(view.VisibleText("src/App.cs"));
            Assert.NotNull(view.VisibleText("индекс ↔ рабочая копия")); // контекст диффа второй строкой
            var diff = view.Find<DiffView>()!;
            Assert.True(diff.IsEffectivelyVisible);
            Assert.Equal([" using A;", "-old();", "+new();", "+more();"], Lines(diff)); // номер строки — отдельным TextBlock, в тексте только маркер
            Assert.NotNull(diff.VisibleText("3")); // номера строк
            Assert.Equal(Color.Parse("#7be394"), ((ISolidColorBrush)Lines(diff, "+new();").Foreground!).Color);
            Assert.Equal(Color.Parse("#ffa8a2"), ((ISolidColorBrush)Lines(diff, "-old();").Foreground!).Color);
            Assert.Equal(Color.Parse("#7be394"), ((ISolidColorBrush)view.VisibleText("+2")!.Foreground!).Color);
            window.Snapshot("r07-git-diff");

            window.Click(Row(view, "README.md", staged: true)); // Staged → HEAD ↔ индекс
            await Ui.UntilAsync(() => git.DiffIsStaged && git.Diff is not null);
            window.UpdateLayout();
            Assert.NotNull(view.VisibleText("HEAD ↔ индекс"));
            Assert.NotNull(view.VisibleText("новый")); // файл новый
            diff = view.Find<DiffView>()!;
            Assert.Equal(["+# hello"], Lines(diff));

            window.Click(view.Find<Button>(button => button.Command == git.CloseDiffCommand)!); // «✕»
            window.UpdateLayout();
            Assert.Null(view.Find<DiffView>(d => d.IsEffectivelyVisible));

            await window.ClickScrolledAsync(Commit(view, "Панель файлов")); // коммит → git/show: тело с файлами и диффом (строка может быть ниже прокрутки)
            await Ui.UntilAsync(() => git.Commits[0].Detail is not null);
            window.UpdateLayout();
            Assert.NotNull(view.VisibleText("Иван Ivanov <ivan@example.com>"));
            Assert.NotNull(view.VisibleText("a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9b0"));
            Assert.NotNull(view.VisibleText("родители: b1b2c3d"));
            Assert.NotNull(view.VisibleText("Дерево и просмотр файла"));
            Assert.NotNull(view.VisibleText("бинарный")); // logo.png — без хунков
            Assert.Equal(2, view.All<DiffView>(d => d.IsEffectivelyVisible).Count()); // App.cs в теле (бинарный — пустой блок)
            window.Snapshot("r07-git-log");

            await window.ClickScrolledAsync(view.Find<Button>(button => button.Command == git.MoreCommitsCommand)!); // «ещё» — внизу панели
            await Ui.UntilAsync(() => git.Commits.Count == 3);
            window.UpdateLayout();
            Assert.NotNull(view.VisibleText("init"));
            Assert.Null(view.VisibleText("ещё")); // страниц больше нет
        });
    }

    [Fact]
    public async Task Git_panel_shows_not_a_repository_dimmed()
    {
        var supervisor = SessionScenario.Supervisor(fake =>
        {
            fake.On(Methods.GitStatus, request => RpcMessage.Failure(request.Id, new RpcError((int)RpcErrorCode.NotARepository, "not a git repository", null)));
            fake.On(Methods.GitLog, request => RpcMessage.Failure(request.Id, new RpcError((int)RpcErrorCode.NotARepository, "not a git repository", null)));
        });
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            var dock = app.Shell!.Dock;
            dock.Show("git");
            dock.Move("git", "changes");
            await Ui.UntilAsync(() => session.Panels.Git.NotRepository);
            window.UpdateLayout();
            var view = window.Find<GitPanelView>()!;
            Assert.NotNull(view.VisibleText("Это не репозиторий"));
            Assert.Null(view.VisibleText("Изменения")); // разделы скрыты
            Assert.Null(view.VisibleText("История"));
            Assert.Null(app.Shell.Dock.Panel("git")!.Subtitle);
            window.Snapshot("r07-git-norepo");
        });
    }

    private static GitDiffParams DiffOf(RpcMessage request) =>
        JsonSerializer.Deserialize(request.Params ?? RpcMessage.EmptyObject, ProtocolJson.Wire.GitDiffParams)!;

    private static GitLogParams Log(RpcMessage request) =>
        JsonSerializer.Deserialize(request.Params ?? RpcMessage.EmptyObject, ProtocolJson.Wire.GitLogParams)!;

    /// <summary>Строка Changes/Staged по имени файла и списку.</summary>
    private static Button Row(Visual view, string text, bool staged) =>
        view.Find<Button>(button => button.Classes.Contains("row") && button.CommandParameter is GitChangeViewModel change && change.Name == text && change.Staged == staged)
        ?? throw new InvalidOperationException("Строка не найдена: " + text);

    /// <summary>Строка истории по теме коммита.</summary>
    private static Button Commit(Visual view, string subject) =>
        view.Find<Button>(button => button.Classes.Contains("row") && button.CommandParameter is GitCommitViewModel { Subject: var text } && text == subject)
        ?? throw new InvalidOperationException("Коммит не найден: " + subject);

    /// <summary>Буква статуса — TextBlock в строке (первый TextBlock кнопки).</summary>
    private static TextBlock Letter(Visual view, string text) => view.VisibleText(text)!;

    private static string[] Lines(DiffView diff) => diff.Find<ItemsControl>()!.Items!.Cast<Rharness.Desktop.Views.Home.DiffLine>().Select(line => line.Text).ToArray();

    private static TextBlock Lines(DiffView diff, string text) => diff.VisibleText(text)!;
}
