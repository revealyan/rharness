using System.Text;
using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Storage;
using Rharness.Supervisor.Tests.Harnesses;
using Rharness.Supervisor.Tests.Host;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>
/// R0.3b: <c>foreign/*</c> на настоящем SQLite и временном «родном хранилище»: список до/после импорта (includeImported,
/// importedCount), импорт → <c>session/list</c> содержит строку с <c>source = imported</c>, <c>session/history</c> отдаёт
/// реплики человека и ответы в порядке seq, повторный импорт заменяет, «забыть» чистит; ошибки.
/// </summary>
public sealed class ForeignSessionsTests : IDisposable
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static readonly DateTime T0 = new(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "rharness-foreign-" + Guid.NewGuid().ToString("N"));

    private readonly SqliteSessionStore _store;

    private readonly ForeignSessions _foreign;

    private readonly SessionsTestSetup _setup;

    public ForeignSessionsTests()
    {
        Directory.CreateDirectory(_root);
        var native = new ClaudeNativeSessions(Path.Combine(_root, "projects"));
        _store = SqliteSessionStore.Open(new FakePathProvider(Path.Combine(_root, "data")));
        _foreign = new ForeignSessions(native, new HarnessCatalog(), _store);
        _setup = new SessionsTestSetup(store: _store);
        Write("C--work-app", "sess-a.jsonl", SessionA());
        Write("C--work-app", "sess-b.jsonl", Line(1, "user", "\"Второй проект\""), Line(2, "assistant", """[{"type":"text","text":"ок"}]"""));
    }

    public void Dispose()
    {
        _store.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // файл ещё держит ОС — не предмет теста
        }
    }

    [Fact]
    public async Task Список_ДоИмпортаВсеЧужие_ПослеСкрыта_IncludeImportedПоказываетСПометкой()
    {
        var before = await _foreign.ListAsync(new("claude"), Ct);
        Assert.Equal((2, 0), (before.Sessions.Length, before.ImportedCount));
        Assert.All(before.Sessions, s => Assert.False(s.Imported));

        var imported = await _foreign.ImportAsync(new("claude", "sess-a"), Ct);

        var after = await _foreign.ListAsync(new("claude"), Ct);
        Assert.Equal(("sess-b", 1), (Assert.Single(after.Sessions).NativeId, after.ImportedCount));
        var all = await _foreign.ListAsync(new("claude", IncludeImported: true), Ct);
        Assert.Equal([true, false], all.Sessions.Select(s => s.Imported).ToArray());
        Assert.Equal(imported.SessionId, _store.List().Single(r => r.Source == SessionSource.Imported).Id);
    }

    [Fact]
    public async Task Импорт_СтрокаИСобытия_СписокИсторияResumeКлюч_ПорядокSeq()
    {
        var result = await _foreign.ImportAsync(new("claude", "sess-a"), Ct);
        Assert.Equal((11, 1, false), (result.EventCount, result.SkippedLines, result.Truncated));

        var row = _store.Find(result.SessionId)!;
        Assert.Equal((SessionSource.Imported, SessionState.Exited, (SessionEndReason?)null, "sess-a", "Ручное имя"), (row.Source, row.State, row.EndReason, row.HarnessSessionId, row.Title));
        Assert.Equal((@"C:\work\app", "glm-test", "claude", string.Empty), (row.ProjectPath, row.Model, row.Harness, row.AccountId));

        var listed = _setup.Manager.List().Single(s => s.SessionId == result.SessionId);
        Assert.Equal((SessionState.Exited, (SessionEndReason?)null, SessionSource.Imported, "Ручное имя"), (listed.State, listed.EndReason, listed.Source, listed.Title));

        var history = await _setup.Manager.HistoryAsync(new(result.SessionId), Ct);
        Assert.Equal(new long[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 }, history.Events.Select(e => e.Seq).ToArray());
        Assert.Equal(
            new[] { Kinds.UserMessage, Kinds.ThinkingDelta, Kinds.TextDelta, Kinds.ToolStart, Kinds.Command, Kinds.ToolEnd, Kinds.ToolStart, Kinds.FileEdit, Kinds.ToolEnd, Kinds.TextDelta, Kinds.TurnEnd },
            history.Events.Select(e => e.Kind).ToArray());
        Assert.Equal("Собери проект", Assert.IsType<UserMessageEvent>(history.Events[0]).Text);
        var command = Assert.IsType<CommandEvent>(history.Events[4]);
        Assert.Equal("dotnet build", command.Command);
        var bashEnd = Assert.IsType<ToolEndEvent>(history.Events[5]);
        Assert.Equal(("Build succeeded", false, 0, 4000), (bashEnd.Output, bashEnd.IsError, bashEnd.ExitCode, bashEnd.DurationMs)); // 4 с от tool_use до результата
        var edit = Assert.IsType<FileEditEvent>(history.Events[7]);
        Assert.Equal((@"src\App.cs", 1, 1), (edit.Path, edit.AddLines, edit.DelLines));
        Assert.Contains("-old", edit.Diff);
        var turn = Assert.IsType<TurnEndEvent>(history.Events[10]);
        Assert.Equal((T0.AddSeconds(12), StopReason.EndTurn), (turn.At, turn.StopReason));
        Assert.Null(history.NextAfterSeq);
    }

    [Fact]
    public async Task ИмпортПовторно_Заменяет_ЗабытьЧистит_ПовторноНNotFound()
    {
        var first = await _foreign.ImportAsync(new("claude", "sess-a"), Ct);
        var second = await _foreign.ImportAsync(new("claude", "sess-a"), Ct);
        Assert.NotEqual(first.SessionId, second.SessionId); // новый наш id
        Assert.Equal(second.SessionId, Assert.Single(_store.List()).Id); // прежняя строка и её события ушли
        Assert.Empty(_store.Events(first.SessionId, 0, 100));
        Assert.Equal(11, _store.Events(second.SessionId, 0, 100).Count);

        Assert.Equal((int)RpcErrorCode.SessionNotFound, (await SessionAssert.ErrorOf(_foreign.ForgetAsync(new("s_nope"), Ct))).Code);
        await _foreign.ForgetAsync(new(second.SessionId), Ct);
        Assert.Empty(_store.List());
        Assert.Empty(_store.Events(second.SessionId, 0, 100));
        Assert.Equal((int)RpcErrorCode.SessionNotFound, (await SessionAssert.ErrorOf(_foreign.ForgetAsync(new(second.SessionId), Ct))).Code);
        Assert.Equal(0, (await _foreign.ListAsync(new("claude"), Ct)).ImportedCount);
    }

    [Fact]
    public async Task Ошибки_НесуществующийИндекс_НеизвестныйХарнес_ПустойФайл()
    {
        var missing = await SessionAssert.ErrorOf(_foreign.ImportAsync(new("claude", "nope"), Ct));
        Assert.Equal(((-32602), "nativeId", "notFound"), (missing.Code, missing.Data!.Value.GetProperty("field").GetString(), missing.Data.Value.GetProperty("reason").GetString()));

        var unknown = await SessionAssert.ErrorOf(_foreign.ImportAsync(new("gemini", "sess-a"), Ct));
        Assert.Equal((int)RpcErrorCode.HarnessUnknown, unknown.Code);
        Assert.Equal((int)RpcErrorCode.HarnessUnknown, (await SessionAssert.ErrorOf(_foreign.ListAsync(new("gemini"), Ct))).Code);
        // Codex в каталоге (R0.11a), но чужие сессии читаем пока только у Claude: NOT_SUPPORTED foreign:codex
        var codex = await SessionAssert.ErrorOf(_foreign.ListAsync(new("codex"), Ct));
        Assert.Equal((-32014, """{"feature":"foreign:codex"}"""), (codex.Code, codex.Data!.Value.GetRawText()));
        Assert.Equal(-32602, (await SessionAssert.ErrorOf(_foreign.ImportAsync(new("claude", ""), Ct))).Code);

        Write("C--work-app", "sess-empty.jsonl");
        var empty = await SessionAssert.ErrorOf(_foreign.ImportAsync(new("claude", "sess-empty"), Ct));
        Assert.Equal(-32602, empty.Code);
    }

    [Fact]
    public async Task Провод_РоутерRegisterForeign_ParamsИResultJson_ОшибкиРаздела6()
    {
        var router = new MethodRouter(SupervisorInfo.Handshake());
        router.RegisterForeign(_foreign);
        Assert.Equal((int)RpcErrorCode.NotInitialized, (await router.CallAsync(1, Methods.ForeignList, """{"harness":"claude"}"""))!.Error!.Code);
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var imported = await router.CallAsync(2, Methods.ForeignImport, """{"harness":"claude","nativeId":"sess-a"}""");
        Assert.Null(imported!.Error);
        Assert.Contains("\"skippedLines\":1", imported.Result!.Value.GetRawText());
        Assert.Contains("\"truncated\":false", imported.Result.Value.GetRawText());

        var list = await router.CallAsync(3, Methods.ForeignList, """{"harness":"claude","includeImported":true}""");
        var json = list!.Result!.Value.GetRawText();
        Assert.Contains("\"importedCount\":1", json);
        Assert.Contains("\"nativeId\":\"sess-a\"", json);
        Assert.Contains("\"imported\":true", json);
        Assert.DoesNotContain("\"source\"", json); // source — поле session/list, не foreign/list

        var hidden = await router.CallAsync(4, Methods.ForeignList, """{"harness":"claude"}""");
        Assert.DoesNotContain("sess-a", hidden!.Result!.Value.GetRawText());

        var missing = await router.CallAsync(5, Methods.ForeignImport, """{"harness":"claude","nativeId":"nope"}""");
        Assert.Equal("""{"field":"nativeId","reason":"notFound"}""", missing!.Error!.Data!.Value.GetRawText());
        var noHarness = await router.CallAsync(6, Methods.ForeignList, "{}");
        Assert.Equal(-32602, noHarness!.Error!.Code);
        Assert.Equal(-32602, (await router.CallAsync(7, Methods.ForeignForget, "{}"))!.Error!.Code);
        var unknown = await router.CallAsync(8, Methods.ForeignForget, """{"sessionId":"s_nope"}""");
        Assert.Equal("""{"sessionId":"s_nope"}""", unknown!.Error!.Data!.Value.GetRawText());
    }

    private static string Line(int index, string type, string content, string? extra = null, string sessionId = "sess-b") =>
        $$"""{"type":"{{type}}","message":{"role":"{{(type == "user" ? "user" : "assistant")}}","model":"glm-test","content":{{content}}},"uuid":"u{{index}}","timestamp":"{{T0.AddSeconds(index):yyyy-MM-dd'T'HH:mm:ss.fff'Z'}}","cwd":"C:\\work\\app","sessionId":"{{sessionId}}","version":"2.1.229","gitBranch":"main"{{(extra is null ? "" : "," + extra)}}}""";

    /// <summary>Полный диалог: реплика → размышление и текст → Bash (команда, результат с exitCode) → Edit (дифф) → ответ; вокруг — служебные строки.</summary>
    private static string[] SessionA() =>
    [
        """{"type":"queue-operation","operation":"enqueue","sessionId":"sess-a"}""",
        Line(1, "user", """[{"type":"text","text":"Собери проект"}]""", sessionId: "sess-a"),
        """{"type":"user","isMeta":true,"message":{"role":"user","content":"<local-command-caveat>…"},"uuid":"m1","sessionId":"sess-a"}""",
        """{"type":"user","isCompactSummary":true,"message":{"role":"user","content":"This session is being continued…"},"uuid":"m2","sessionId":"sess-a"}""",
        Line(2, "assistant", """[{"type":"thinking","thinking":"Сначала посмотрю"},{"type":"text","text":"Запускаю сборку"}]""", sessionId: "sess-a"),
        Line(3, "assistant", """[{"type":"tool_use","id":"call_bash","name":"Bash","input":{"command":"dotnet build"}}]""", sessionId: "sess-a"),
        """{"type":"assistant","isSidechain":true,"message":{"role":"assistant","content":[{"type":"text","text":"внутри сабагента"}]},"uuid":"side1","sessionId":"sess-a"}""",
        $$"""{"type":"user","message":{"role":"user","content":[{"tool_use_id":"call_bash","type":"tool_result","content":"Build succeeded"}]},"uuid":"u4","timestamp":"{{T0.AddSeconds(7):yyyy-MM-dd'T'HH:mm:ss.fff'Z'}}","toolUseResult":{"stdout":"Build succeeded","exitCode":0},"cwd":"C:\\work\\app","sessionId":"sess-a"}""",
        Line(8, "assistant", """[{"type":"tool_use","id":"call_edit","name":"Edit","input":{"file_path":"C:\\work\\app\\src\\App.cs","old_string":"old","new_string":"new"}}]""", sessionId: "sess-a"),
        Line(9, "user", """[{"tool_use_id":"call_edit","type":"tool_result","content":"The file has been updated successfully."}]""", sessionId: "sess-a"),
        """{"type":"custom-title","customTitle":"Ручное имя","sessionId":"sess-a"}""",
        """{это не json""",
        Line(12, "assistant", """[{"type":"text","text":"Готово"}]""", sessionId: "sess-a"),
    ];

    private void Write(string directory, string file, params string[] lines)
    {
        var path = Path.Combine(_root, "projects", directory, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, lines, new UTF8Encoding(false));
    }
}
