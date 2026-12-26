using System.Text;
using Rharness.Protocol;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Storage;
using Rharness.Supervisor.Tests.Accounts;

namespace Rharness.Supervisor.Tests.Storage;

/// <summary>
/// Родное хранилище Claude Code на временном каталоге: список по голове и хвосту (slug → путь, имена по приоритету,
/// счётчики без дублей на стыке, пустые и вложенные файлы сабагентов не в списке), корень из окружения, лимиты импорта
/// (последние 2 000 записей, битые строки считаются, чтение с конца режет строку на границе).
/// </summary>
public sealed class ClaudeNativeSessionsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "rharness-native-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // файл ещё держит ОС — не предмет теста
        }
    }

    private static readonly DateTime T0 = new(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);

    /// <summary>Запись с корректным timestamp: T0 + index секунд.</summary>
    private static string Line(int index, string type, string content, string? extra = null, string sessionId = "sess-a") =>
        $$"""{"type":"{{type}}","message":{"role":"{{(type == "user" ? "user" : "assistant")}}","model":"glm-test","content":{{content}}},"uuid":"u{{index}}","timestamp":"{{T0.AddSeconds(index):yyyy-MM-dd'T'HH:mm:ss.fff'Z'}}","cwd":"C:\\work\\app","sessionId":"{{sessionId}}","version":"2.1.229","gitBranch":"main"{{(extra is null ? "" : "," + extra)}}}""";

    private string Write(string directory, string file, params string[] lines)
    {
        var path = Path.Combine(_root, directory, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, lines, new UTF8Encoding(false));
        return path;
    }

    [Fact]
    public void Список_ПрямыеДети_ИменаПоПриоритету_ПутьИзCwd_ПоследниеСверху_ПустойПропущен()
    {
        Write("C--work-app", "sess-a.jsonl",
            Line(1, "user", """[{"type":"text","text":"Первый вопрос про тесты"}]"""),
            Line(2, "assistant", """[{"type":"text","text":"Ответ"}]"""),
            """{"type":"ai-title","aiTitle":"Автоимя","sessionId":"sess-a"}""",
            """{"type":"custom-title","customTitle":"Ручное имя","sessionId":"sess-a"}""");
        Write("C--work-app", "sess-b.jsonl",
            Line(300, "user", """[{"type":"text","text":"Вторая сессия с очень длинным первым сообщением, которое в имени обрезается до шестидесяти символов"}]""", sessionId: "sess-b"),
            Line(301, "assistant", """[{"type":"text","text":"…"}]""", sessionId: "sess-b"));
        Write("C--work-app", "empty.jsonl");
        Write("C--work-app", Path.Combine("sess-a", "subagents", "agent-x.jsonl"), Line(1, "user", """[{"type":"text","text":"внутри агента"}]""", "\"isSidechain\":true"));

        var sessions = new ClaudeNativeSessions(_root).List();

        Assert.Equal(new[] { "sess-b", "sess-a" }, sessions.Select(s => s.NativeId).ToArray()); // последняя сверху
        var a = sessions[1];
        Assert.Equal(("Ручное имя", @"C:\work\app", "2.1.229", "main", "glm-test"), (a.Title, a.ProjectPath, a.Version, a.GitBranch, a.Model));
        Assert.Equal((2, false, false, false, null, false), (a.MessageCount, a.Imported, a.IsSidechain, a.Sampled, a.ParentNativeId, a.Imported));
        Assert.Equal(new DateTime(2026, 12, 20, 10, 0, 1, DateTimeKind.Utc), a.StartedAt);
        Assert.Equal(new DateTime(2026, 12, 20, 10, 0, 2, DateTimeKind.Utc), a.LastAt); // у title-записей timestamp нет
        Assert.Equal(SessionTitles.MaxLength + 1, sessions[0].Title!.Length); // без custom/ai-title — первая реплика, обрезанная
        Assert.True(sessions[0].SizeBytes > 0);
    }

    [Fact]
    public void ГоловаИХвост_БезДублейНаСтыке_SampledTrue_ХвостНужен()
    {
        var lines = Enumerable.Range(1, 300).Select(i => Line(i, i % 2 == 0 ? "assistant" : "user", $$"""[{"type":"text","text":"реплика {{i}}"}]""")).ToArray();
        Write("C--work-app", "sess-long.jsonl", lines);

        var info = new ClaudeNativeSessions(_root).Summarize(Path.Combine(_root, "C--work-app", "sess-long.jsonl"))!;

        Assert.True(info.Sampled);
        Assert.Equal(300, info.MessageCount); // 200 головы + 200 хвоста с перекрытием в 100 — по uuid без дублей
        Assert.Equal(T0.AddSeconds(1), info.StartedAt);
        Assert.Equal(T0.AddSeconds(300), info.LastAt);
    }

    [Fact]
    public void Лимиты_СтрокБольше20000_Последние2000Записей_БитыеСчитаются()
    {
        var lines = new List<string>();
        for (var i = 1; i <= ClaudeNativeReader.MaxImportLines + 5; i++)
        {
            lines.Add(i % 500 == 0 ? "{битая строка" : Line(i, "user", "\"текст " + i + "\""));
        }

        var file = Write("C--work-app", "sess-big.jsonl", [.. lines]);

        var native = ClaudeNativeReader.Read(file);
        Assert.True(native.Truncated);
        Assert.Equal(ClaudeNativeReader.TailLines - 4, native.Records.Count); // последние 2 000 строк минус 4 битые
        Assert.Equal("текст " + (ClaudeNativeReader.MaxImportLines + 5), native.Records[^1].HumanText);
        Assert.Equal(4, native.SkippedLines); // битые каждые 500 строк; в последних 2 000 строках их 4 (18500…20000)
        Assert.Equal(ClaudeNativeReader.MaxImportLines + 5, native.LineCount);
    }

    [Fact]
    public async Task Лимит_БайтБольше50МБ_ТолькоХвост()
    {
        var path = Path.Combine(_root, "C--work-app", "sess-huge.jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // 51 МБ коротких строк: последние 2 000 — «хвост N», остальное — «заполнение»
        await using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var filler = Encoding.UTF8.GetBytes("{\"type\":\"user\",\"message\":{\"role\":\"user\",\"content\":\"заполнение\"},\"uuid\":\"f\"}\n");
            var ct = TestContext.Current.CancellationToken;
            while (stream.Length < ClaudeNativeReader.MaxImportBytes + 1)
            {
                await stream.WriteAsync(filler, ct);
            }

            for (var i = 0; i < 1500; i++)
            {
                await stream.WriteAsync(Encoding.UTF8.GetBytes($"{{\"type\":\"user\",\"message\":{{\"role\":\"user\",\"content\":\"хвост {i}\"}},\"uuid\":\"t{i}\"}}\n"), ct);
            }
        }

        var native = ClaudeNativeReader.Read(path);
        Assert.True(native.Truncated);
        Assert.Equal(ClaudeNativeReader.TailLines, native.Records.Count); // последние 2 000 строк: 500 заполнителя + 1 500 «хвост»
        Assert.Equal(("заполнение", "хвост 1499"), (native.Records[0].HumanText, native.Records[^1].HumanText));
        Assert.Equal(0, native.SkippedLines);
    }

    [Fact]
    public void ХвостСКонца_ГраницаРежетСтроку_КороткийФайлЦеликом()
    {
        var lines = Enumerable.Range(1, 5000).Select(i => $$"""{"type":"user","uuid":"u{{i}}"}""").ToArray();
        var file = Write("C--work-app", "sess-tail.jsonl", lines);

        var tail = ClaudeNativeReader.Tail(file, 10);
        Assert.Equal(10, tail.Count);
        Assert.Equal("""{"type":"user","uuid":"u5000"}""", tail[^1]);
        Assert.All(tail, l => Assert.StartsWith("""{"type":"user","uuid":"u""", l)); // ни одной обрезанной

        Assert.Equal([.. lines], ClaudeNativeReader.Tail(file, 10_000));

        var shortFile = Write("C--work-app", "sess-head.jsonl", Line(1, "user", "\"a\""), Line(2, "user", "\"b\""), Line(3, "user", "\"c\""));
        var (head, complete) = ClaudeNativeReader.ReadHead(shortFile);
        Assert.True(complete); // файл кончился раньше 200 записей — хвост не нужен
        Assert.Equal(new DateTime(2026, 12, 20, 10, 0, 3, DateTimeKind.Utc), head[^1].Timestamp);
    }

    [Fact]
    public void Slug_Путь_КореньИзОкружения_FindFile()
    {
        Assert.Equal("C--work-app", ClaudeNativeSessions.PathToSlug(@"C:\work\app"));
        Assert.Equal(@"C:\work\app", ClaudeNativeSessions.SlugToPath("C--work-app"));
        Assert.Equal("/home/user", ClaudeNativeSessions.SlugToPath("-home-user"));

        var environment = new FakeEnvironmentProvider { Values = { ["USERPROFILE"] = @"C:\Users\tester" } };
        Assert.Equal(@"C:\Users\tester\.claude\projects", ClaudeNativeSessions.ResolveRoot(environment));
        environment.Values["CLAUDE_CONFIG_DIR"] = @"C:\cfg";
        Assert.Equal(@"C:\cfg\projects", ClaudeNativeSessions.ResolveRoot(environment));

        var sessions = new ClaudeNativeSessions(_root);
        Write("C--work-app", "sess-find.jsonl", Line(1, "user", "\"найти меня\""));
        Assert.Equal(Path.Combine(_root, "C--work-app", "sess-find.jsonl"), sessions.FindFile("sess-find"));
        Assert.Null(sessions.FindFile("nope"));
        Assert.Null(sessions.FindFile("..\\..\\secret"));
        Assert.Null(sessions.FindFile(Path.Combine("x", "y")));
        Assert.Empty(new ClaudeNativeSessions(Path.Combine(_root, "нет-такого")).List());
        Assert.Equal("найти меня", sessions.Read("sess-find")!.Records[0].HumanText);
        Assert.Null(sessions.Read("nope"));
    }
}
