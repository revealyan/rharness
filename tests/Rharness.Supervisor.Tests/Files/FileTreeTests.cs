using Rharness.Protocol;
using Rharness.Supervisor.Files;
using Rharness.Supervisor.Git;
using Rharness.Supervisor.Tests.Git;

namespace Rharness.Supervisor.Tests.Files;

/// <summary>Дерево файлов: обход без git (служебные каталоги и джанкшны пропущены, пустые каталоги есть), глубина, лимит с truncated, git-режим на фейковом лаунчере (удалённый из индекса не показан, проигнорированное свернуто), откат на обход без git.exe.</summary>
public class FileTreeTests : IDisposable
{
    private readonly TempProject _project = new();

    public void Dispose() => _project.Dispose();

    [Fact]
    public async Task БезGit_Обход_СлужебныеКаталогиПропущены_ПустыеЕсть()
    {
        _project.File("README.md", "привет");
        _project.File("src/a.cs", "class A {}");
        _project.File("src/sub/b.cs", "x");
        _project.File("bin/x.dll", "binary");
        _project.File("obj/x.obj", "x");
        _project.File("node_modules/pkg/index.js", "{}");
        _project.Dir(".git");
        _project.File(".git/config", "[core]");
        _project.Dir("docs");
        var link = _project.Junction("src/alias", _project.Dir("bin/real")) ?? throw new InvalidOperationException("mklink /J не удался"); // джанкшн не обходится
        var tree = new FileTree();

        var result = await tree.ListAsync(_project.Root, null, TestContext.Current.CancellationToken);

        Assert.Equal(_project.Root, result.Root);
        Assert.False(result.Truncated);
        Assert.Equal(
            [
                ("README.md", FileKind.File, (long?)12, false), // «привет» в UTF-8 — 12 байт
                ("docs", FileKind.Dir, (long?)null, false),
                ("src", FileKind.Dir, (long?)null, false),
                ("src/a.cs", FileKind.File, (long?)10, false),
                ("src/sub", FileKind.Dir, (long?)null, false),
                ("src/sub/b.cs", FileKind.File, (long?)1, false),
            ],
            result.Entries.Select(e => (e.Path, e.Kind, e.Size, e.Ignored)).ToArray());
        Assert.All(result.Entries, e => Assert.NotNull(e.ModifiedAt));
        Directory.Delete(link);
    }

    [Fact]
    public async Task ГлубинаРежетПоСегментам_КаталогиОстаются()
    {
        _project.File("README.md", "x");
        _project.File("src/sub/deep/b.cs", "x");
        _project.Dir("docs");
        var tree = new FileTree();

        var one = await tree.ListAsync(_project.Root, 1, TestContext.Current.CancellationToken);
        var two = await tree.ListAsync(_project.Root, 2, TestContext.Current.CancellationToken);

        Assert.Equal(["README.md", "docs", "src"], one.Entries.Select(e => e.Path));
        Assert.Equal(["README.md", "docs", "src", "src/sub"], two.Entries.Select(e => e.Path)); // файла нет — глубже, а каталог показан
        Assert.Empty((await tree.ListAsync(_project.Root, 0, TestContext.Current.CancellationToken)).Entries);
    }

    [Fact]
    public async Task ЛимитЗаписей_Truncated()
    {
        for (var i = 0; i < 10; i++)
        {
            _project.File($"f{i}.txt", "x");
        }

        var small = await new FileTree(maxEntries: 4).ListAsync(_project.Root, null, TestContext.Current.CancellationToken);
        var big = await new FileTree(maxEntries: 100).ListAsync(_project.Root, null, TestContext.Current.CancellationToken);

        Assert.Equal((4, true), (small.Entries.Length, small.Truncated));
        Assert.Equal(["f0.txt", "f1.txt", "f2.txt", "f3.txt"], small.Entries.Select(e => e.Path)); // обрезаем отсортированное
        Assert.Equal((10, false), (big.Entries.Length, big.Truncated));
    }

    [Fact]
    public async Task GitРепозиторий_СписокКакВGit_УдалённыйИзИндексаНеПоказан_IgnoredСвёрнут()
    {
        _project.Dir(".git");
        _project.File("README.md", "x");
        _project.File("src/a.cs", "x");
        _project.File("src/sub/b.cs", "xx");
        _project.File("node_modules/pkg/index.js", "{}");
        _project.File("bin/x.dll", "ignored too");
        var launcher = new FakeGitLauncher
        {
            OnLaunch = start => start.Arguments.Contains("--ignored")
                ? (0, "node_modules/\0bin/\0", "")
                : (0, "README.md\0src/a.cs\0src/sub/b.cs\0gone.cs\0", ""),
        };
        var tree = new FileTree(new GitRunner(() => "git.exe", launcher));

        var result = await tree.ListAsync(_project.Root, null, TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                ("README.md", FileKind.File, false),
                ("bin", FileKind.Dir, true),
                ("node_modules", FileKind.Dir, true),
                ("src", FileKind.Dir, false),
                ("src/a.cs", FileKind.File, false),
                ("src/sub", FileKind.Dir, false),
                ("src/sub/b.cs", FileKind.File, false),
            ],
            result.Entries.Select(e => (e.Path, e.Kind, e.Ignored)).ToArray());
        Assert.Equal(2, launcher.Starts.Count);
        Assert.Equal(@"--no-pager -c core.quotepath=false -c diff.noprefix=false -c diff.mnemonicPrefix=false ls-files -z --cached --others --exclude-standard", string.Join(' ', launcher.Starts[0].Arguments));
    }

    [Fact]
    public async Task GitРепозиторийБезGitExe_ОткатНаОбход()
    {
        _project.Dir(".git");
        _project.File("README.md", "x");
        _project.File("bin/x.dll", "x");
        var launcher = new FakeGitLauncher();

        var result = await new FileTree(new GitRunner(() => null, launcher)).ListAsync(_project.Root, null, TestContext.Current.CancellationToken);

        Assert.Equal(["README.md"], result.Entries.Select(e => e.Path));
        Assert.Empty(launcher.Starts);
    }

    [Fact]
    public void Репозиторий_УзнаётсяПоФайлуИлиКаталогуGit_ВЛюбомПредке()
    {
        Assert.False(FileTree.IsRepository(_project.Root));
        _project.File("sub/.git", "gitdir: ../.git/worktrees/x");
        Assert.True(FileTree.IsRepository(_project.Full("sub/deep")));
        Assert.False(FileTree.IsRepository(_project.Root));
        _project.Dir(".git");
        Assert.True(FileTree.IsRepository(_project.Root));
    }
}
