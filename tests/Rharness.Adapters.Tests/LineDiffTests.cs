using Rharness.Adapters;

namespace Rharness.Adapters.Tests;

/// <summary>Дифф для правок «старый текст → новый текст»: общий префикс/суффикс не входят в hunk.</summary>
public class LineDiffTests
{
    [Fact]
    public void Замена_ТолькоИзменённыеСтроки()
    {
        var result = LineDiff.Replace("src/App.cs", "using System;\nold();\n}\n", "using System;\nnew();\n}\n");
        Assert.Equal(1, result.AddLines);
        Assert.Equal(1, result.DelLines);
        Assert.Equal("--- a/src/App.cs\n+++ b/src/App.cs\n@@ -1,1 +1,1 @@\n-old();\n+new();\n", result.Diff);
    }

    [Fact]
    public void Замена_БезИзменений_ТолькоЗаголовок()
    {
        var result = LineDiff.Replace("a.txt", "same\n", "same\n");
        Assert.Equal(0, result.AddLines);
        Assert.Equal(0, result.DelLines);
        Assert.Equal("--- a/a.txt\n+++ b/a.txt\n", result.Diff);
    }

    [Fact]
    public void Замена_CRLF_ИБезЗавершающегоПеревода_КакОбычныеСтроки()
    {
        var result = LineDiff.Replace("w.txt", "a\r\nb", "a\r\nB");
        Assert.Equal("@@ -1,1 +1,1 @@\n-b\n+B\n", result.Diff.Replace("--- a/w.txt\n+++ b/w.txt\n", string.Empty));
    }

    [Fact]
    public void НесколькоЗамен_ПоОдномуHunkНаКаждую()
    {
        var result = LineDiff.Hunks("m.txt", [("one\n", "ONE\n"), ("two\n", "TWO\n")]);
        Assert.Equal(2, result.AddLines);
        Assert.Equal(2, result.DelLines);
        Assert.Equal(2, Count(result.Diff, "@@ "));
        Assert.Contains("-one\n+ONE\n", result.Diff);
        Assert.Contains("-two\n+TWO\n", result.Diff);
    }

    [Fact]
    public void НовыйФайл_ИзДевНул_ВсеСтрокиДобавлены()
    {
        var result = LineDiff.Added("n.txt", "first\nsecond\n");
        Assert.Equal(2, result.AddLines);
        Assert.Equal(0, result.DelLines);
        Assert.Equal("--- /dev/null\n+++ b/n.txt\n@@ -0,0 +1,2 @@\n+first\n+second\n", result.Diff);
    }

    [Fact]
    public void ПустойНовыйФайл_БезHunk()
    {
        var result = LineDiff.Added("empty.txt", string.Empty);
        Assert.Equal(0, result.AddLines);
        Assert.Equal("--- /dev/null\n+++ b/empty.txt\n", result.Diff);
    }

    private static int Count(string text, string part)
    {
        var count = 0;
        for (var i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + 1, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
