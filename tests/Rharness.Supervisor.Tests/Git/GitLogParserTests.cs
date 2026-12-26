using Rharness.Protocol;
using Rharness.Supervisor.Git;

namespace Rharness.Supervisor.Tests.Git;

/// <summary>Разбор <c>git log --numstat -z --format=…</c> (образец снят с git 2.53): поля коммита, numstat после NUL-терминатора, бинарный «- -», переименование тремя токенами, время в UTC.</summary>
public class GitLogParserTests
{
    private const string Merge = "81c7a56d79d6d9fba4b699a8aac047bb62583332";
    private const string Feat = "0cf73d1eafd296ace2a496f27236316706571cc";
    private const string First = "4401b5204238ce80e6f3a72dcfb8992197b0adf0";

    [Fact]
    public void ТриКоммита_СлияниеСNumstat_ТелоБезХвоста_ПереименованиеИБинарный()
    {
        var output =
            $"{Merge}\081c7a56\0{Feat} {First}\0T\02026-12-26T02:19:13+03:00\0merge feat\0\0\n1\t0\tfeat.txt\0" +
            $"{Feat}\00cf73d1\0{First}\0T\02026-12-26T02:19:13+03:00\0feat\0\0\n1\t0\tfeat.txt\0" +
            $"{First}\04401b52\0\0T\02026-12-26T02:19:12+03:00\0first\0body line 1\nbody line 2\n\0\n-\t-\tbin.dat\01\t0\tdel.txt\01\t0\tnoeol.txt\00\t1\tren.txt\02\t0\trenamed.txt\02\t1\tsrc/f1.txt\01\t0\tsrc/sub/f2.txt\01\t1\t\0r1.txt\0r2.txt\0";

        var commits = GitLogParser.Parse(output);

        Assert.Equal(3, commits.Length);
        var merge = commits[0];
        Assert.Equal((Merge, "81c7a56", 2, "T", new DateTime(2026, 12, 25, 23, 19, 13, DateTimeKind.Utc), "merge feat", (string?)null), (merge.Hash, merge.ShortHash, merge.Parents.Length, merge.Author, merge.AuthoredAt, merge.Subject, merge.Body));
        Assert.Equal([Feat, First], merge.Parents);
        Assert.Equal(new CommitStats(1, 0, 1), merge.Stats);
        var first = commits[2];
        Assert.Equal(Array.Empty<string>(), first.Parents);
        Assert.Equal("body line 1\nbody line 2", first.Body);
        Assert.Equal(new CommitStats(8, 3, 8), first.Stats); // 8 файлов, включая бинарный (0/0) и переименование (1/1)
        Assert.Equal(DateTimeKind.Utc, first.AuthoredAt.Kind);
    }

    [Fact]
    public void ПустойПоток_Ничего_ХешПроверяется()
    {
        Assert.Empty(GitLogParser.Parse(string.Empty));
        Assert.Empty(GitLogParser.Parse("\0\0"));

        Assert.True(GitLogParser.IsRevision("81c7a56"));
        Assert.True(GitLogParser.IsRevision(Merge));
        Assert.False(GitLogParser.IsRevision("--output=x"));
        Assert.False(GitLogParser.IsRevision("HEAD"));
        Assert.False(GitLogParser.IsRevision("abc")); // короче 4
        Assert.False(GitLogParser.IsRevision(Merge + "0"));
    }
}
