using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude.Tests;

/// <summary>Инструменты: toolStart → command (Bash) → toolEnd; Edit/MultiEdit/Write → fileEdit с диффом; стриминг дельтами.</summary>
public class ClaudeToolTests
{
    [Fact]
    public async Task Инструменты_ПорядокСобытийИПоля()
    {
        var (_, events) = await AdapterTestRun.RunAsync(new FakeProcessLauncher(AdapterTestRun.Fixture("tools.jsonl")));

        Assert.Equal(
            [Kinds.ProcessState, Kinds.ToolStart, Kinds.Command, Kinds.ToolEnd, Kinds.ToolStart, Kinds.FileEdit, Kinds.ToolEnd,
             Kinds.ToolStart, Kinds.FileEdit, Kinds.ToolEnd, Kinds.ToolStart, Kinds.FileEdit, Kinds.ToolEnd, Kinds.TextDelta,
             Kinds.Usage, Kinds.TurnEnd, Kinds.ProcessState, Kinds.SessionEnd],
            AdapterTestRun.KindsOf(events));

        var bashStart = events.OfType<ToolStartEvent>().First();
        Assert.Equal("call_bash1", bashStart.ToolCallId);
        Assert.Equal("Bash", bashStart.Name);
        Assert.Equal("""{"command":"dotnet test","description":"Run tests"}""", bashStart.Input.GetRawText());

        var command = AdapterTestRun.Single<CommandEvent>(events);
        Assert.Equal("call_bash1", command.ToolCallId);
        Assert.Equal("dotnet test", command.Command);
        Assert.Null(command.Cwd);

        var bashEnd = events.OfType<ToolEndEvent>().First();
        Assert.Equal("call_bash1", bashEnd.ToolCallId);
        Assert.False(bashEnd.IsError);
        Assert.Equal(0, bashEnd.ExitCode);
        Assert.Null(bashEnd.Truncated);
        Assert.StartsWith("Passed!", bashEnd.Output, StringComparison.Ordinal);
        Assert.True(bashEnd.DurationMs >= 0);
    }

    [Fact]
    public async Task Правки_ДиффИСчётчики_ПутьОтносительноПроекта()
    {
        var (_, events) = await AdapterTestRun.RunAsync(new FakeProcessLauncher(AdapterTestRun.Fixture("tools.jsonl")));
        var edits = events.OfType<FileEditEvent>().ToList();
        Assert.Equal(["call_edit1", "call_multi1", "call_write1"], edits.Select(e => e.ToolCallId));

        Assert.Equal("src/App.cs", edits[0].Path);
        Assert.Equal(1, edits[0].AddLines);
        Assert.Equal(1, edits[0].DelLines);
        Assert.Equal("--- a/src/App.cs\n+++ b/src/App.cs\n@@ -1,1 +1,1 @@\n-old();\n+new();\n", edits[0].Diff);

        Assert.Equal("README.md", edits[1].Path);
        Assert.Equal(2, edits[1].AddLines);
        Assert.Equal(2, edits[1].DelLines);
        Assert.Contains("-текст\n+Текст\n", edits[1].Diff, StringComparison.Ordinal);

        Assert.Equal("notes.txt", edits[2].Path);
        Assert.Equal(2, edits[2].AddLines);
        Assert.Equal(0, edits[2].DelLines);
        Assert.StartsWith("--- /dev/null\n+++ b/notes.txt\n@@ -0,0 +1,2 @@\n+line1\n+line2\n", edits[2].Diff, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ВыводИнструмента_РежетсяДоМегабайта_СПризнакомУсечения()
    {
        var big = new string('x', TextLimits.MaxToolOutputChars + 10);
        var lines = AdapterTestRun.Fixture("tools.jsonl");
        var toolResult = $$$"""{"type":"user","message":{"role":"user","content":[{"tool_use_id":"call_bash1","type":"tool_result","content":"{{{big}}}","is_error":false}]}}""";
        var (_, events) = await AdapterTestRun.RunAsync(new FakeProcessLauncher(new[] { lines[0], lines[1], toolResult, lines[10] }));

        var end = AdapterTestRun.Single<ToolEndEvent>(events);
        Assert.True(end.Truncated);
        Assert.Equal(TextLimits.MaxToolOutputChars, end.Output.Length);
    }

    [Fact]
    public async Task Стриминг_ДельтыТекстаИРазмышления_ПолныеБлокиНеДублируются()
    {
        var (_, events) = await AdapterTestRun.RunAsync(new FakeProcessLauncher(AdapterTestRun.Fixture("partial.jsonl")));

        Assert.Equal(
            [Kinds.ProcessState, Kinds.ThinkingDelta, Kinds.ThinkingDelta, Kinds.ThinkingEnd, Kinds.TextDelta, Kinds.TextDelta,
             Kinds.Usage, Kinds.TurnEnd, Kinds.ProcessState, Kinds.SessionEnd],
            AdapterTestRun.KindsOf(events));
        Assert.Equal(["Сначала", " думаю"], events.OfType<ThinkingDeltaEvent>().Select(t => t.Text));
        Assert.Equal(["При", "вет"], events.OfType<TextDeltaEvent>().Select(t => t.Text));
        Assert.True(AdapterTestRun.Single<ThinkingEndEvent>(events).DurationMs >= 0);
    }
}
