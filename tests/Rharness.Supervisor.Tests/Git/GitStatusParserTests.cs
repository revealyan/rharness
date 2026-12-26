using Rharness.Protocol;
using Rharness.Supervisor.Git;

namespace Rharness.Supervisor.Tests.Git;

/// <summary>Разбор porcelain v1 -z -b (образцы сняты с git 2.53): заголовок ветки с ahead/behind, M/A/D/R/?/!, staged и unstaged по X/Y, конфликты, отделённый HEAD, путь подкаталога.</summary>
public class GitStatusParserTests
{
    [Fact]
    public void Заголовок_ВеткаUpstreamAheadBehind()
    {
        var result = GitStatusParser.Parse("## main...origin/main [ahead 2, behind 1]\0");

        Assert.Equal(("main", "origin/main", 2, 1), (result.Branch, result.Upstream, result.Ahead, result.Behind));
        var plain = GitStatusParser.Parse("## feature/x\0");
        Assert.Equal(("feature/x", (string?)null, 0, 0), (plain.Branch, plain.Upstream, plain.Ahead, plain.Behind));
        var onlyAhead = GitStatusParser.Parse("## main...origin/main [ahead 1]\0");
        Assert.Equal((1, 0), (onlyAhead.Ahead, onlyAhead.Behind));
        var detached = GitStatusParser.Parse("## HEAD (no branch)\0 M x\0");
        Assert.Equal(("HEAD", true), (detached.Branch, detached.Changes.Length == 1));
        Assert.Equal("fresh", GitStatusParser.Parse("## No commits yet on fresh\0").Branch);
        Assert.Empty(GitStatusParser.Parse("").Changes);
    }

    [Fact]
    public void Изменения_StagedИUnstaged_РазныеСтатусы()
    {
        const string output =
            "## main\0" +
            " M a.cs\0" +        // правка в рабочей копии
            "M  staged.cs\0" +   // правка в индексе
            "MM both.cs\0" +     // в обоих — две записи
            "A  added.cs\0" +      // добавлен в индекс
            "AM new.cs\0" +      // …и потом ещё правлен
            "D  gone.cs\0" +     // удалён из индекса
            " D deleted.cs\0" +  // удалён на диске, в индексе есть
            "R  r2.txt\0r1.txt\0" + // переименование в индексе: сначала новый путь, потом старый
            "?? untracked.txt\0" +
            "!! ignored.log\0" +
            "UU conflict.cs\0" +
            "T  mode.cs\0";      // смена типа (файл ↔ симлинк) — как modified

        var result = GitStatusParser.Parse(output);

        Assert.Equal(
            [
                ("a.cs", FileStatus.Modified, false),
                ("staged.cs", FileStatus.Modified, true),
                ("both.cs", FileStatus.Modified, true),
                ("both.cs", FileStatus.Modified, false),
                ("added.cs", FileStatus.Added, true),
                ("new.cs", FileStatus.Added, true),
                ("new.cs", FileStatus.Modified, false),
                ("gone.cs", FileStatus.Deleted, true),
                ("deleted.cs", FileStatus.Deleted, false),
                ("r2.txt", FileStatus.Renamed, true),
                ("untracked.txt", FileStatus.Untracked, false),
                ("ignored.log", FileStatus.Ignored, false),
                ("conflict.cs", FileStatus.Unmerged, false),
                ("mode.cs", FileStatus.Modified, true),
            ],
            result.Changes.Select(c => (c.Path, c.Status, c.Staged)));
        Assert.Equal("r1.txt", result.Changes[9].OldPath);
        Assert.All(result.Changes.Where(c => c != result.Changes[9]), c => Assert.Null(c.OldPath));
    }

    [Fact]
    public void Подкаталог_ПутиОтКорняРепозитория_ОбрезаютсяДоПроекта_ЧужноеОтбрасывается()
    {
        const string output = "## main\0 M src/sub/x.cs\0?? src/new.cs\0R  src/r2.cs\0src/r1.cs\0 M README.md\0";

        var result = GitStatusParser.Parse(output, "src/");

        Assert.Equal(["sub/x.cs", "new.cs", "r2.cs"], result.Changes.Select(c => c.Path));
        Assert.Equal("r1.cs", result.Changes[2].OldPath);
        Assert.Equal("src/sub/x.cs", GitStatusParser.Parse(output).Changes[0].Path); // без префикса — как дал git
    }
}
