using Rharness.Supervisor.Storage;

namespace Rharness.Supervisor.Tests.Storage;

/// <summary>Разбор строки родного jsonl Claude Code (фикстуры — по форме настоящих файлов, тексты нейтральные): сообщения, блоки, служебные записи, битые строки.</summary>
public class ClaudeNativeRecordTests
{
    /// <summary>Путь в JSON-тексте (с экранированными обратными слешами) и как он читается.</summary>
    private const string CwdJson = """C:\\work\\app""";

    private const string Cwd = @"C:\work\app";

    private static string User(string contentJson, string extra = "") =>
        $$"""{"parentUuid":null,"isSidechain":false,"promptId":"p1","type":"user","message":{"role":"user","content":{{contentJson}}},"uuid":"u1","timestamp":"2026-12-20T10:00:00.123Z","cwd":"{{CwdJson}}","sessionId":"sess-1","version":"2.1.229","gitBranch":"main"{{extra}}}""";

    [Fact]
    public void Человек_СтрокойИМассивом_Реплика_НеMeta_НеСводка()
    {
        var array = ClaudeNativeRecord.Parse(User("""[{"type":"text","text":"Покажи тесты"}]"""))!;
        Assert.Equal(("user", "sess-1", Cwd, "2.1.229", "main"), (array.Type, array.SessionId, array.Cwd, array.Version, array.GitBranch));
        Assert.Equal(new DateTime(2026, 12, 20, 10, 0, 0, 123, DateTimeKind.Utc), array.Timestamp!.Value);
        Assert.True(array.IsHumanMessage);
        Assert.Equal("Покажи тесты", array.HumanText);

        var line = ClaudeNativeRecord.Parse(User("\"  простой текст  \""))!;
        Assert.Equal("простой текст", line.HumanText);

        var slash = ClaudeNativeRecord.Parse(User("\"<command-name>/usage</command-name>\\n  <command-message>usage</command-message>\""))!;
        Assert.Equal("/usage", slash.HumanText);

        Assert.False(ClaudeNativeRecord.Parse(User("""[{"type":"text","text":"<local-command-caveat>…</local-command-caveat>"}]""", ""","isMeta":true"""))!.IsHumanMessage);
        Assert.False(ClaudeNativeRecord.Parse(User("\"This session is being continued…\"", ""","isCompactSummary":true,"isVisibleInTranscriptOnly":true"""))!.IsHumanMessage);
        Assert.False(ClaudeNativeRecord.Parse(User("""[{"type":"image","source":{"data":"…"}}]"""))!.IsHumanMessage); // картинка без текста — не реплика
    }

    [Fact]
    public void ToolResult_СтрокойИМассивом_Ошибка_НеРеплика()
    {
        var asString = ClaudeNativeRecord.Parse(User("""[{"tool_use_id":"call_1","type":"tool_result","content":"Task #1 created","is_error":false}]"""))!;
        var block = Assert.Single(asString.ToolResults);
        Assert.Equal(("call_1", "Task #1 created", false), (block.ToolUseId, block.Text, block.IsError));
        Assert.False(asString.IsHumanMessage);

        var asArray = ClaudeNativeRecord.Parse(User("""[{"tool_use_id":"call_2","type":"tool_result","content":[{"type":"text","text":"строка 1"},{"type":"text","text":"строка 2"}],"is_error":true}]"""))!;
        Assert.Equal(("строка 1\nстрока 2", true), (Assert.Single(asArray.ToolResults).Text, asArray.ToolResults[0].IsError));
    }

    [Fact]
    public void Ассистент_Блоки_McpСтрокаАргументов_Обёрнута()
    {
        var record = ClaudeNativeRecord.Parse(
            """{"type":"assistant","message":{"role":"assistant","model":"glm-test","content":[{"type":"thinking","thinking":"Думаю"},{"type":"text","text":"Готово"},{"type":"tool_use","id":"call_a","name":"Bash","input":{"command":"dotnet test"}},{"type":"mcp_tool_use","id":"call_b","name":"webReader","server_name":"web_reader","input":"{\"url\":\"https://example.invalid\"}"}]},"uuid":"a1","timestamp":"2026-12-20T10:00:05.000Z","cwd":"C:\\work\\app","sessionId":"sess-1","version":"2.1.229","gitBranch":"main"}""")!;
        Assert.Equal(("assistant", "glm-test", 4), (record.Type, record.Message!.Model, record.Message.Blocks.Count));
        Assert.Equal(("thinking", "Думаю"), (record.Message.Blocks[0].Type, record.Message.Blocks[0].Text));
        var bash = record.Message.Blocks[2];
        Assert.Equal(("tool_use", "call_a", "Bash"), (bash.Type, bash.ToolUseId, bash.Name));
        Assert.Equal("""{"command":"dotnet test"}""", bash.Input!.Value.GetRawText());
        var mcp = record.Message.Blocks[3];
        Assert.Equal("tool_use", mcp.Type);
        Assert.Equal("""{"input":"{\"url\":\"https://example.invalid\"}"}""", mcp.Input!.Value.GetRawText());
        Assert.True(record.IsDialog);
        Assert.False(record.IsHumanMessage); // роль assistant — не реплика человека, даже с текстовым блоком
    }

    [Fact]
    public void СлужебныеЗаписи_ИмяПоПриоритету_Сайдчейн()
    {
        Assert.Equal(("custom-title", "Имя сессии"), (ClaudeNativeRecord.Parse("""{"type":"custom-title","customTitle":"Имя сессии","sessionId":"s"}""")!.Type, ClaudeNativeRecord.Parse("""{"type":"custom-title","customTitle":"Имя сессии","sessionId":"s"}""")!.Title));
        Assert.Equal(("ai-title", "Автоимя"), (ClaudeNativeRecord.Parse("""{"type":"ai-title","aiTitle":"Автоимя","sessionId":"s"}""")!.Type, ClaudeNativeRecord.Parse("""{"type":"ai-title","aiTitle":"Автоимя","sessionId":"s"}""")!.Title));
        Assert.Equal("Сводка", ClaudeNativeRecord.Parse("""{"type":"summary","summary":"Сводка","leafUuid":"u9"}""")!.Title);
        Assert.Equal("attachment", ClaudeNativeRecord.Parse("""{"type":"attachment","attachment":{"type":"environment"},"uuid":"x"}""")!.Type);
        var side = ClaudeNativeRecord.Parse(User("""[{"type":"text","text":"внутри агента"}]""", ",\"isSidechain\":true,\"agentId\":\"agent-1\""))!;
        Assert.True(side.IsSidechain);
        Assert.False(side.IsHumanMessage);
        Assert.False(side.IsDialog);
    }

    [Fact]
    public void БитаяСтрока_Пустая_БезType_НеОбъект_Null()
    {
        Assert.Null(ClaudeNativeRecord.Parse("не json"));
        Assert.Null(ClaudeNativeRecord.Parse("{\"type\":\"user\",\"message\":")); // оборван
        Assert.Null(ClaudeNativeRecord.Parse(string.Empty));
        Assert.Null(ClaudeNativeRecord.Parse("   "));
        Assert.Null(ClaudeNativeRecord.Parse("""{"message":{"role":"user","content":"x"}}""")); // без type
        Assert.Null(ClaudeNativeRecord.Parse("""["type"]"""));
    }
}
