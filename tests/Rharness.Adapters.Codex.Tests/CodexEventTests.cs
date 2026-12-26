using System.Text.Json;
using Rharness.Adapters;
using Rharness.Adapters.Codex;
using Rharness.Protocol;

namespace Rharness.Adapters.Codex.Tests;

/// <summary>
/// Маппинг уведомлений app-server в события (docs/protocol.md, раздел 4 и 8): дельты текста и размышления, элементы
/// команда / правка / MCP / поиск → toolStart (+ command) → toolEnd, правки → fileEdit с диффом и счётчиками,
/// tokenUsage → usage, turn/completed → turnEnd (failed → перед ним error), неизвестное — пропускается.
/// </summary>
public class CodexEventTests
{
    private const string T = "thr_abc";
    private const string Turn = "turn_1";

    private static string Notify(string method, string parameters) => "{\"method\":\"" + method + "\",\"params\":" + parameters + "}";

    private static string Started(string item) => Notify("item/started", $"{{\"threadId\":\"{T}\",\"turnId\":\"{Turn}\",\"startedAtMs\":1,\"item\":{item}}}");

    private static string Completed(string item) => Notify("item/completed", $"{{\"threadId\":\"{T}\",\"turnId\":\"{Turn}\",\"completedAtMs\":2,\"item\":{item}}}");

    private static string TurnCompleted(string status, int? durationMs = 3200, string? error = null) =>
        Notify("turn/completed", $"{{\"threadId\":\"{T}\",\"turn\":{{\"id\":\"{Turn}\",\"items\":[],\"status\":\"{status}\",\"error\":{error ?? "null"},\"durationMs\":{(durationMs is { } d ? d : "null")}}}}}");

    [Fact]
    public async Task ТекстДельтами_ИтогНеДублируется_КонецХода()
    {
        var (launcher, _, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec(prompt: "Привет"));
        await CodexTestRun.WaitForFrameAsync(launcher.Server, "turn/start");

        await launcher.Server.EmitAsync(Notify("item/started", $"{{\"threadId\":\"{T}\",\"turnId\":\"{Turn}\",\"item\":{{\"type\":\"agentMessage\",\"id\":\"msg_1\",\"text\":\"\"}}}}"));
        await launcher.Server.EmitAsync(Notify("item/agentMessage/delta", $"{{\"threadId\":\"{T}\",\"turnId\":\"{Turn}\",\"itemId\":\"msg_1\",\"delta\":\"При\"}}"));
        await launcher.Server.EmitAsync(Notify("item/agentMessage/delta", $"{{\"threadId\":\"{T}\",\"turnId\":\"{Turn}\",\"itemId\":\"msg_1\",\"delta\":\"вет\"}}"));
        await launcher.Server.EmitAsync(Completed($"{{\"type\":\"agentMessage\",\"id\":\"msg_1\",\"text\":\"Привет\"}}"));
        await launcher.Server.EmitAsync(TurnCompleted("completed"));
        launcher.Server.End(0);

        var events = await CodexTestRun.CollectAsync(run.Events);
        Assert.Equal(
            [Kinds.ProcessState, Kinds.TextDelta, Kinds.TextDelta, Kinds.TurnEnd, Kinds.ProcessState, Kinds.SessionEnd],
            CodexTestRun.KindsOf(events));
        Assert.Equal(["При", "вет"], events.OfType<TextDeltaEvent>().Select(e => e.Text));
        var end = CodexTestRun.Single<TurnEndEvent>(events);
        Assert.Equal((3200, StopReason.EndTurn), (end.DurationMs, end.StopReason));
    }

    [Fact]
    public async Task ТекстБезДельт_ЦелымКускомВItemCompleted()
    {
        var (launcher, _, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        await launcher.Server.EmitAsync(Started($"{{\"type\":\"agentMessage\",\"id\":\"msg_1\",\"text\":\"\"}}"));
        await launcher.Server.EmitAsync(Completed($"{{\"type\":\"agentMessage\",\"id\":\"msg_1\",\"text\":\"Целиком\"}}"));
        launcher.Server.End(0);

        var events = await CodexTestRun.CollectAsync(run.Events);
        Assert.Equal("Целиком", CodexTestRun.Single<TextDeltaEvent>(events).Text);
    }

    [Fact]
    public async Task Размышление_DeltaИThinkingEnd()
    {
        var (launcher, _, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        await launcher.Server.EmitAsync(Started($"{{\"type\":\"reasoning\",\"id\":\"rs_1\",\"summary\":[],\"content\":[]}}"));
        await launcher.Server.EmitAsync(Notify("item/reasoning/summaryTextDelta", $"{{\"threadId\":\"{T}\",\"turnId\":\"{Turn}\",\"itemId\":\"rs_1\",\"delta\":\"Думаю\",\"summaryIndex\":0}}"));
        await launcher.Server.EmitAsync(Notify("item/reasoning/textDelta", $"{{\"threadId\":\"{T}\",\"turnId\":\"{Turn}\",\"itemId\":\"rs_1\",\"delta\":\"…\",\"contentIndex\":0}}"));
        await launcher.Server.EmitAsync(Completed($"{{\"type\":\"reasoning\",\"id\":\"rs_1\",\"summary\":[\"Думаю\"],\"content\":[\"…\"]}}"));
        launcher.Server.End(0);

        var events = await CodexTestRun.CollectAsync(run.Events);
        Assert.Equal(["Думаю", "…"], events.OfType<ThinkingDeltaEvent>().Select(e => e.Text));
        Assert.Single(events.OfType<ThinkingEndEvent>());
    }

    [Fact]
    public async Task РазмышлениеБезДельт_SummaryЦелымКускомИEnd()
    {
        var (launcher, _, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        await launcher.Server.EmitAsync(Started($"{{\"type\":\"reasoning\",\"id\":\"rs_1\",\"summary\":[],\"content\":[]}}"));
        await launcher.Server.EmitAsync(Completed($"{{\"type\":\"reasoning\",\"id\":\"rs_1\",\"summary\":[\"Коротко\"],\"content\":[]}}"));
        launcher.Server.End(0);

        var events = await CodexTestRun.CollectAsync(run.Events);
        Assert.Equal(["Коротко"], events.OfType<ThinkingDeltaEvent>().Select(e => e.Text));
        Assert.Single(events.OfType<ThinkingEndEvent>());
    }

    [Fact]
    public async Task Команда_ToolStartCommandToolEndСКодомИДлительностью_OutputDeltaПропущен()
    {
        var (launcher, _, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        await launcher.Server.EmitAsync(Started($"{{\"type\":\"commandExecution\",\"id\":\"cmd_1\",\"command\":\"dotnet test\",\"cwd\":\"{CodexTestRun.WorkingDirectory.Replace("\\", "\\\\")}\",\"status\":\"inProgress\",\"commandActions\":[]}}"));
        await launcher.Server.EmitAsync(Notify("item/commandExecution/outputDelta", $"{{\"threadId\":\"{T}\",\"turnId\":\"{Turn}\",\"itemId\":\"cmd_1\",\"delta\":\"Passed!\\n\"}}"));
        await launcher.Server.EmitAsync(Completed($"{{\"type\":\"commandExecution\",\"id\":\"cmd_1\",\"command\":\"dotnet test\",\"cwd\":\"{CodexTestRun.WorkingDirectory.Replace("\\", "\\\\")}\",\"status\":\"completed\",\"commandActions\":[],\"aggregatedOutput\":\"Passed!\\n\",\"exitCode\":0,\"durationMs\":1500}}"));
        launcher.Server.End(0);

        var events = await CodexTestRun.CollectAsync(run.Events);
        Assert.Empty(events.OfType<ErrorEvent>());
        var kinds = CodexTestRun.KindsOf(events);
        Assert.Equal([Kinds.ProcessState, Kinds.ToolStart, Kinds.Command, Kinds.ToolEnd, Kinds.ProcessState, Kinds.SessionEnd], kinds);
        var start = CodexTestRun.Single<ToolStartEvent>(events);
        Assert.Equal(("cmd_1", "shell"), (start.ToolCallId, start.Name));
        Assert.Equal("dotnet test", start.Input.String("command"));
        var command = CodexTestRun.Single<CommandEvent>(events);
        Assert.Equal(("cmd_1", "dotnet test"), (command.ToolCallId, command.Command));
        Assert.Null(command.Cwd); // cwd совпадает с папкой сессии — не дублируем
        var end = CodexTestRun.Single<ToolEndEvent>(events);
        Assert.Equal(("cmd_1", "Passed!\n", false, 1500, 0), (end.ToolCallId, end.Output, end.IsError, end.DurationMs, end.ExitCode));
    }

    [Fact]
    public async Task Правки_FileEditПоКаждомуФайлу_ИToolEnd()
    {
        var (launcher, _, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        var changes = $$"""
            [
              {"path":"C:\\work\\app\\src\\App.cs","kind":"update","diff":"--- a/src/App.cs\n+++ b/src/App.cs\n@@ -10,1 +10,2 @@\n-old\n+new\n+more\n"},
              {"path":"C:\\work\\app\\README.md","kind":"add","diff":"# Привет\n"},
              {"path":"C:\\work\\app\\old.txt","kind":"delete","diff":"первая\nвторая\n"}
            ]
            """;
        await launcher.Server.EmitAsync(Started($"{{\"type\":\"fileChange\",\"id\":\"fc_1\",\"changes\":{changes},\"status\":\"inProgress\"}}"));
        await launcher.Server.EmitAsync(Completed($"{{\"type\":\"fileChange\",\"id\":\"fc_1\",\"changes\":{changes},\"status\":\"completed\"}}"));
        launcher.Server.End(0);

        var events = await CodexTestRun.CollectAsync(run.Events);
        Assert.Equal(
            [Kinds.ProcessState, Kinds.ToolStart, Kinds.FileEdit, Kinds.FileEdit, Kinds.FileEdit, Kinds.ToolEnd, Kinds.ProcessState, Kinds.SessionEnd],
            CodexTestRun.KindsOf(events));
        var edits = events.OfType<FileEditEvent>().ToList();
        Assert.Equal(("src/App.cs", 2, 1), (edits[0].Path, edits[0].AddLines, edits[0].DelLines));
        Assert.Contains("+more", edits[0].Diff);
        Assert.Equal(("README.md", 1, 0), (edits[1].Path, edits[1].AddLines, edits[1].DelLines));
        Assert.Equal(("old.txt", 0, 2), (edits[2].Path, edits[2].AddLines, edits[2].DelLines));
        Assert.All(edits, e => Assert.Equal("fc_1", e.ToolCallId));
        Assert.Equal("apply_patch", CodexTestRun.Single<ToolStartEvent>(events).Name);
        var end = CodexTestRun.Single<ToolEndEvent>(events);
        Assert.Equal(("apply_patch: completed", false), (end.Output, end.IsError));
    }

    [Fact]
    public async Task ПравкиОтклонены_FileEditНет_ToolEndСОшибкой()
    {
        var (launcher, _, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        await launcher.Server.EmitAsync(Started($"{{\"type\":\"fileChange\",\"id\":\"fc_1\",\"changes\":[{{\"path\":\"C:\\\\work\\\\app\\\\a.cs\",\"kind\":\"add\",\"diff\":\"x\\n\"}}],\"status\":\"inProgress\"}}"));
        await launcher.Server.EmitAsync(Completed($"{{\"type\":\"fileChange\",\"id\":\"fc_1\",\"changes\":[],\"status\":\"declined\"}}"));
        launcher.Server.End(0);

        var events = await CodexTestRun.CollectAsync(run.Events);
        Assert.DoesNotContain(Kinds.FileEdit, CodexTestRun.KindsOf(events));
        Assert.True(CodexTestRun.Single<ToolEndEvent>(events).IsError);
    }

    [Fact]
    public async Task McpИПоиск_Инструменты()
    {
        var (launcher, _, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        await launcher.Server.EmitAsync(Started($"{{\"type\":\"mcpToolCall\",\"id\":\"mcp_1\",\"server\":\"github\",\"tool\":\"search_issues\",\"status\":\"inProgress\",\"arguments\":{{\"q\":\"bug\"}}}}"));
        await launcher.Server.EmitAsync(Completed($"{{\"type\":\"mcpToolCall\",\"id\":\"mcp_1\",\"server\":\"github\",\"tool\":\"search_issues\",\"status\":\"completed\",\"arguments\":{{\"q\":\"bug\"}},\"result\":{{\"content\":[{{\"type\":\"text\",\"text\":\"3 issues\"}}]}},\"durationMs\":40}}"));
        await launcher.Server.EmitAsync(Started($"{{\"type\":\"webSearch\",\"id\":\"ws_1\",\"query\":\"codex app-server\",\"action\":{{\"type\":\"search\",\"query\":\"codex app-server\"}}}}"));
        await launcher.Server.EmitAsync(Completed($"{{\"type\":\"webSearch\",\"id\":\"ws_1\",\"query\":\"codex app-server\",\"action\":{{\"type\":\"search\",\"queries\":[\"codex app-server\"]}}}}"));
        launcher.Server.End(0);

        var events = await CodexTestRun.CollectAsync(run.Events);
        var starts = events.OfType<ToolStartEvent>().ToList();
        Assert.Equal(["github/search_issues", "web_search"], starts.Select(s => s.Name));
        Assert.Equal("bug", starts[0].Input.String("q"));
        Assert.Equal("codex app-server", starts[1].Input.String("query"));
        var ends = events.OfType<ToolEndEvent>().ToList();
        Assert.Equal("3 issues", ends[0].Output);
        Assert.Equal(40, ends[0].DurationMs);
        Assert.Equal("codex app-server", ends[1].Output);
    }

    [Fact]
    public async Task Usage_ИзTokenUsageUpdated_ХодПровалился_ErrorИTurnEnd()
    {
        var (launcher, _, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        await launcher.Server.EmitAsync(Notify("thread/tokenUsage/updated", $"{{\"threadId\":\"{T}\",\"turnId\":\"{Turn}\",\"tokenUsage\":{{\"total\":{{\"totalTokens\":100,\"inputTokens\":80,\"cachedInputTokens\":50,\"cacheWriteInputTokens\":0,\"outputTokens\":20,\"reasoningOutputTokens\":0}},\"last\":{{\"totalTokens\":100,\"inputTokens\":80,\"cachedInputTokens\":50,\"cacheWriteInputTokens\":0,\"outputTokens\":20,\"reasoningOutputTokens\":5}},\"modelContextWindow\":272000}}}}"));
        await launcher.Server.EmitAsync(TurnCompleted("failed", 1200, $"{{\"message\":\"429 Too Many Requests\",\"codexErrorInfo\":{{\"httpConnectionFailed\":{{\"httpStatusCode\":429}}}}}}"));
        launcher.Server.End(0);

        var events = await CodexTestRun.CollectAsync(run.Events);
        Assert.Equal([Kinds.ProcessState, Kinds.Usage, Kinds.Error, Kinds.TurnEnd, Kinds.ProcessState, Kinds.SessionEnd], CodexTestRun.KindsOf(events));
        var usage = CodexTestRun.Single<UsageEvent>(events);
        Assert.Equal((80, 20, 50, null, 100, 272000), (usage.InputTokens, usage.OutputTokens, usage.CacheReadTokens, usage.CacheWriteTokens, usage.ContextUsedTokens, usage.ContextWindowTokens));
        var error = CodexTestRun.Single<ErrorEvent>(events);
        Assert.Equal(("httpConnectionFailed", "429 Too Many Requests", true), (error.Code, error.Message, error.Recoverable));
        Assert.Equal(StopReason.Error, CodexTestRun.Single<TurnEndEvent>(events).StopReason);
    }

    [Fact]
    public async Task УведомлениеОшибки_СобытиеError_НеизвестноеПропущено()
    {
        var (launcher, _, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        await launcher.Server.EmitAsync(Notify("error", $"{{\"threadId\":\"{T}\",\"turnId\":\"{Turn}\",\"error\":{{\"message\":\"usage limit exceeded\",\"codexErrorInfo\":\"usageLimitExceeded\"}}}}"));
        await launcher.Server.EmitAsync(Notify("thread/started", $"{{\"thread\":{{\"id\":\"{T}\"}}}}"));
        await launcher.Server.EmitAsync(Notify("hook/started", "{\"threadId\":\"x\"}"));
        await launcher.Server.EmitAsync(Notify("turn/plan/updated", $"{{\"threadId\":\"{T}\",\"turnId\":\"{Turn}\",\"plan\":[{{\"step\":\"do\",\"status\":\"inProgress\"}}]}}"));
        await launcher.Server.EmitAsync("not json");
        launcher.Server.End(0);

        var events = await CodexTestRun.CollectAsync(run.Events);
        var errors = events.OfType<ErrorEvent>().ToList();
        Assert.Equal(["usageLimitExceeded", "malformed_output"], errors.Select(e => e.Code));
        Assert.Equal(2, events.Count(e => e is ErrorEvent)); // thread/started, hook/*, plan — вне модели
    }

    [Fact]
    public async Task КомпакцияКонтекста_CompactBoundaryAuto()
    {
        var (launcher, _, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        await launcher.Server.EmitAsync(Completed($"{{\"type\":\"contextCompaction\",\"id\":\"cc_1\"}}"));
        launcher.Server.End(0);

        var boundary = CodexTestRun.Single<CompactBoundaryEvent>(await CodexTestRun.CollectAsync(run.Events));
        Assert.Equal(CompactTrigger.Auto, boundary.Trigger);
    }

    [Fact]
    public async Task SendMessage_НовыйХодСТемЖеIdНити_ЭхоРепликиПропущено()
    {
        var (launcher, adapter, run, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        await adapter.SendMessageAsync(new UserInput("Ещё"), TestContext.Current.CancellationToken);
        await CodexTestRun.WaitForFrameAsync(launcher.Server, "turn/start");
        await launcher.Server.EmitAsync(Started($"{{\"type\":\"userMessage\",\"id\":\"{Turn}\",\"content\":[{{\"type\":\"text\",\"text\":\"Ещё\",\"text_elements\":[]}}]}}"));
        launcher.Server.End(0);

        var frame = CodexTestRun.Frame(launcher.Server, "turn/start");
        Assert.Equal(CodexTestRun.ThreadId, frame.Get("params")!.Value.String("threadId"));
        var events = await CodexTestRun.CollectAsync(run.Events);
        Assert.DoesNotContain(Kinds.UserMessage, CodexTestRun.KindsOf(events)); // реплику ставит супервизор
        Assert.DoesNotContain(Kinds.ToolStart, CodexTestRun.KindsOf(events));
    }

    [Fact]
    public async Task SendMessageДоИнит_ЖдётОтветаНити_УмероДоНити_Бросает()
    {
        // сервер не отвечает на thread/start: сообщение, как и у ClaudeAdapter, ждёт init; смерть процесса — HarnessStartException
        var launcher = new FakeAppServerLauncher { Server = { Respond = line => FakeAppServer.Method(line) == "initialize" ? [FakeAppServer.Result(line, "{}")] : [] } };
        var adapter = new CodexAdapter(launcher);
        var run = await adapter.StartAsync(CodexTestRun.Spec(), TestContext.Current.CancellationToken);

        var send = adapter.SendMessageAsync(new UserInput("Рано"), TestContext.Current.CancellationToken);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(send.IsCompleted);
        launcher.Server.End(1);

        await Assert.ThrowsAsync<HarnessStartException>(() => send);
        Assert.DoesNotContain(launcher.Server.Requests, line => FakeAppServer.Method(line) == "turn/start");
    }
}
