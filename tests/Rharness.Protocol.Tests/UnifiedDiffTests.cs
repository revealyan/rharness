using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>
/// Разбор unified diff в <see cref="FileDiff"/>: выводы git 2.53 (сняты с живого репозитория — rename, binary, маркер
/// «\ No newline», счётчик без запятой, diff-tree с хешем в первой строке) и строка события <c>fileEdit</c>
/// (<see cref="UnifiedDiff"/> один для обоих источников).
/// </summary>
public class UnifiedDiffTests
{
    [Fact]
    public void ПереименованиеИзменениеБинарный_КакGitDiff()
    {
        const string patch =
            "diff --git a/r1.txt b/r2.txt\nsimilarity index 52%\nrename from r1.txt\nrename to r2.txt\n" +
            "index b8cb000..ba27df3 100644\n--- a/r1.txt\n+++ b/r2.txt\n@@ -1,3 +1,3 @@\n l1\n-l2\n+l2 changed\n l3\n" +
            "diff --git a/bin.dat b/bin.dat\nindex 4e0e1df..3f284d4 100644\nBinary files a/bin.dat and b/bin.dat differ\n";

        var result = UnifiedDiff.Parse(patch);

        Assert.Equal((1, 1, 2), (result.Additions, result.Deletions, result.Files.Length));
        var rename = result.Files[0];
        Assert.Equal(("r1.txt", "r2.txt", false), (rename.OldPath, rename.NewPath, rename.Binary));
        var hunk = Assert.Single(rename.Hunks);
        Assert.Equal((1, 3, 1, 3), (hunk.OldStart, hunk.OldCount, hunk.NewStart, hunk.NewCount));
        Assert.Equal(
            [
                (DiffLineKind.Ctx, "l1", 1, 1), (DiffLineKind.Del, "l2", 2, (int?)null), (DiffLineKind.Add, "l2 changed", (int?)null, 2), (DiffLineKind.Ctx, "l3", 3, 3),
            ],
            hunk.Lines.Select(l => (l.Kind, l.Text, l.OldNumber, l.NewNumber)).ToArray());
        var binary = result.Files[1];
        Assert.Equal(("bin.dat", "bin.dat", true, 0), (binary.OldPath, binary.NewPath, binary.Binary, binary.Hunks.Length));
    }

    [Fact]
    public void МаркерНетПереводаСтроки_ИСчётчикБезЗапятой()
    {
        const string patch =
            "diff --git a/src/f1.txt b/src/f1.txt\nindex a7bc997..95c3df3 100644\n--- a/src/f1.txt\n+++ b/src/f1.txt\n" +
            "@@ -4 +4,2 @@ c\n d\n+noeol2\n\\ No newline at end of file\n";

        var file = Assert.Single(UnifiedDiff.Parse(patch).Files);

        Assert.Equal(("src/f1.txt", "src/f1.txt"), (file.OldPath, file.NewPath));
        var hunk = Assert.Single(file.Hunks);
        Assert.Equal((4, 1, 4, 2), (hunk.OldStart, hunk.OldCount, hunk.NewStart, hunk.NewCount));
        Assert.Equal([DiffLineKind.Ctx, DiffLineKind.Add, DiffLineKind.NoNewline], hunk.Lines.Select(l => l.Kind));
        Assert.Equal(UnifiedDiff.NoNewlineMarker, hunk.Lines[2].Text);
        Assert.Equal((5, (int?)null), (hunk.Lines[1].NewNumber, hunk.Lines[1].OldNumber)); // контекстная d — новая #4, noeol2 — #5
    }

    [Fact]
    public void НовыйИУдалённыйФайл_DiffTreeСХешемВПервойСтроке()
    {
        const string patch =
            "4401b5204238ce80e6f3a72dcfb8992197b0adf0\ndiff --git a/del.txt b/del.txt\nnew file mode 100644\nindex 0000000..6772730\n" +
            "--- /dev/null\n+++ b/del.txt\n@@ -0,0 +1 @@\n+del\n" +
            "diff --git a/gone.txt b/gone.txt\ndeleted file mode 100644\nindex 6772730..0000000\n--- a/gone.txt\n+++ /dev/null\n" +
            "@@ -1 +0,0 @@\n-gone\n\\ No newline at end of file\n";

        var result = UnifiedDiff.Parse(patch);

        Assert.Equal((1, 1), (result.Additions, result.Deletions));
        var added = result.Files[0];
        Assert.Equal((null, "del.txt"), (added.OldPath, added.NewPath));
        Assert.Equal(((int?)null, 1), (added.Hunks[0].Lines[0].OldNumber, added.Hunks[0].Lines[0].NewNumber));
        var deleted = result.Files[1];
        Assert.Equal(("gone.txt", null), (deleted.OldPath, deleted.NewPath));
        Assert.Equal(2, deleted.Hunks[0].Lines.Length); // строка + маркер после исчерпания счётчиков
    }

    [Fact]
    public void ПереименованиеБезХунков_СменаРежима_ПутиИзЗаголовков()
    {
        const string patch =
            "diff --git a/a.txt b/b.txt\nsimilarity index 100%\nrename from a.txt\nrename to b.txt\n" +
            "diff --git a/run.sh b/run.sh\nold mode 100644\nnew mode 100755\n";

        var result = UnifiedDiff.Parse(patch);

        Assert.Equal((0, 0), (result.Additions, result.Deletions));
        Assert.Equal(("a.txt", "b.txt"), (result.Files[0].OldPath, result.Files[0].NewPath));
        Assert.Empty(result.Files[0].Hunks);
        Assert.Equal(("run.sh", "run.sh"), (result.Files[1].OldPath, result.Files[1].NewPath)); // из «diff --git a/x b/x»
        Assert.Empty(result.Files[1].Hunks);
    }

    [Fact]
    public void СтрокаСобытияFileEdit_ТотЖеDTO()
    {
        const string diff = "--- a/src/App.cs\n+++ b/src/App.cs\n@@ -10,1 +10,3 @@\n-old\n+new\n+more";

        var result = UnifiedDiff.Parse(diff);

        var file = Assert.Single(result.Files);
        Assert.Equal(("src/App.cs", "src/App.cs"), (file.OldPath, file.NewPath));
        var hunk = Assert.Single(file.Hunks);
        Assert.Equal((10, 1, 10, 3), (hunk.OldStart, hunk.OldCount, hunk.NewStart, hunk.NewCount));
        Assert.Equal([(DiffLineKind.Del, "old", 10, (int?)null), (DiffLineKind.Add, "new", (int?)null, 10), (DiffLineKind.Add, "more", (int?)null, 11)],
            hunk.Lines.Select(l => (l.Kind, l.Text, l.OldNumber, l.NewNumber)).ToArray());
    }

    [Fact]
    public void НулевойИПустойПатч_ПустойРезультат()
    {
        var result = UnifiedDiff.Parse("");
        Assert.Empty(result.Files);
        Assert.Equal((0, 0, false), (result.Additions, result.Deletions, result.Truncated));
    }

    [Fact]
    public void ДиффСериализуетсяВТомЖеВидеЧтоИЧитается()
    {
        var result = UnifiedDiff.Parse("--- a/x.cs\n+++ b/x.cs\n@@ -1 +1 @@\n-a\n+b\n");
        var json = JsonSerializer.Serialize(new GitDiffResult(result.Files, result.Additions, result.Deletions), ProtocolJson.Wire.GitDiffResult);

        Assert.Contains("\"kind\":\"add\"", json);
        Assert.Contains("{\"kind\":\"add\",\"text\":\"b\",\"newNumber\":1}", json); // нет oldNumber: null-поля не пишутся
        var back = JsonSerializer.Deserialize(json, ProtocolJson.Wire.GitDiffResult)!;
        Assert.Equal(json, JsonSerializer.Serialize(back, ProtocolJson.Wire.GitDiffResult)); // record с массивами сравниваем по проводу
        Assert.Equal(("x.cs", 1, 1), (back.Files[0].NewPath, back.Additions, back.Deletions));
    }
}
