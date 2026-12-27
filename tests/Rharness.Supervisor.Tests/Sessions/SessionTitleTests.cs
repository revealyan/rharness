using Rharness.Protocol;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Storage;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>
/// Имя от модели (features 2.7, R0.5c) на настоящем SQLite: после первого хода насос просит имя — ответ в память, в базу
/// и уведомлением <c>session/renamed</c> (ai); ручное имя не перезаписывается (флаг <c>title_manual</c>); первый промолчал —
/// вторая попытка после третьей реплики; без источника имя остаётся из промпта; продолжение наследует ручное имя.
/// </summary>
public sealed class SessionTitleTests : IDisposable
{
    private const string Prompt = "посчитай сколько будет 2+2 и расскажи анекдот";

    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "rharness-titles-" + Guid.NewGuid().ToString("N"));

    private readonly SqliteSessionStore _store;

    public SessionTitleTests() => _store = SqliteSessionStore.Open(new FakePathProvider(_root));

    public void Dispose()
    {
        _store.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // файл ещё держит ОС
        }
    }

    private SessionsTestSetup Setup(FakeSessionTitler? titler = null) => new(store: _store, titler: titler);

    private static void Turn(FakeHarnessAdapter adapter, string sessionId, string answer)
    {
        adapter.Emit(new TextDeltaEvent(sessionId, 0, default, answer));
        adapter.Emit(new TurnEndEvent(sessionId, 0, default, 5, StopReason.EndTurn));
    }

    [Fact]
    public async Task ПервыйХод_ИмяОтМодели_УведомлениеRenamed_ВБазеИСписке_ВторойХодНеСпрашивает()
    {
        var titler = new FakeSessionTitler();
        var setup = Setup(titler);
        await using var manager = setup.Manager;
        var (adapter, result) = await setup.StartAsync(prompt: Prompt, ct: Ct);
        Turn(adapter, result.SessionId, "Будет четыре.");
        await setup.WaitUntilAsync(() => setup.Renamed().Count == 1, Ct);

        var renamed = Assert.Single(setup.Renamed());
        Assert.Equal((result.SessionId, "Имя от модели", SessionTitleSource.Ai), (renamed.SessionId, renamed.Title, renamed.Source));
        var request = Assert.Single(titler.TitleRequests);
        Assert.Equal((SessionsTestSetup.OAuthAccountId, "glm-test"), (request.AccountId, request.Model));
        Assert.Contains("Человек: " + Prompt, request.Transcript);
        Assert.Contains("Ассистент: Будет четыре.", request.Transcript);
        var row = _store.Find(result.SessionId)!;
        Assert.Equal(("Имя от модели", false), (row.Title, row.TitleManual));
        Assert.Equal("Имя от модели", manager.List()[0].Title);

        await manager.SendMessageAsync(new(result.SessionId, "ещё"), Ct);
        Turn(adapter, result.SessionId, "Ок.");
        await setup.WaitForEventsAsync(7, Ct); // userMessage, processState, text, turnEnd · userMessage, text, turnEnd
        Assert.Single(titler.TitleRequests);
        Assert.Single(setup.Renamed());
    }

    [Fact]
    public async Task РучноеИмяДоОтветаМодели_НеПерезаписывается_ФлагManualВБазе()
    {
        var titler = new FakeSessionTitler { Gate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var setup = Setup(titler);
        await using var manager = setup.Manager;
        var (adapter, result) = await setup.StartAsync(prompt: Prompt, ct: Ct);
        Turn(adapter, result.SessionId, "Четыре.");
        await setup.WaitUntilAsync(() => titler.TitleRequests.Count == 1, Ct);

        await manager.RenameAsync(new(result.SessionId, "Моё имя"), Ct);
        Assert.Equal(SessionTitleSource.Manual, Assert.Single(setup.Renamed()).Source); // ручное — тоже уведомление

        titler.Gate.SetResult("Имя от модели");
        await setup.WaitUntilAsync(() => titler.Answered == 1, Ct);
        await Task.Delay(50, Ct);
        Assert.Single(setup.Renamed()); // ai не пришло
        var row = _store.Find(result.SessionId)!;
        Assert.Equal(("Моё имя", true), (row.Title, row.TitleManual));
        Assert.Equal("Моё имя", manager.List()[0].Title);
    }

    [Fact]
    public async Task ПервыйПромолчал_ПослеТретьейРепликиВторойЗапрос_ДальшеНет()
    {
        var titler = new FakeSessionTitler { OnTitle = attempt => attempt == 1 ? null : "Имя со второго раза" };
        var setup = Setup(titler);
        await using var manager = setup.Manager;
        var (adapter, result) = await setup.StartAsync(prompt: "продолжай", ct: Ct);
        Turn(adapter, result.SessionId, "Продолжаю.");
        await setup.WaitUntilAsync(() => titler.Answered == 1, Ct);
        Assert.Empty(setup.Renamed());
        Assert.Equal("продолжай", manager.List()[0].Title); // промолчала — осталось из промпта

        await manager.SendMessageAsync(new(result.SessionId, "второй вопрос"), Ct);
        Turn(adapter, result.SessionId, "Ответ");
        await setup.WaitForEventsAsync(7, Ct);
        Assert.Single(titler.TitleRequests); // вторая реплика — не повод

        await manager.SendMessageAsync(new(result.SessionId, "третий вопрос"), Ct);
        Turn(adapter, result.SessionId, "Ответ");
        await setup.WaitUntilAsync(() => setup.Renamed().Count == 1, Ct);
        Assert.Equal(2, titler.TitleRequests.Count);
        Assert.Equal(3, titler.TitleRequests[1].Transcript.Split("Человек: ").Length - 1);
        Assert.Equal("Имя со второго раза", _store.Find(result.SessionId)!.Title);

        await manager.SendMessageAsync(new(result.SessionId, "четвёртый"), Ct);
        Turn(adapter, result.SessionId, "Ответ");
        await setup.WaitForEventsAsync(13, Ct);
        Assert.Equal(2, titler.TitleRequests.Count);
        Assert.Single(setup.Renamed());
    }

    [Fact]
    public async Task БезИсточника_ИмяИзПромпта_БезУведомлений()
    {
        var setup = Setup();
        await using var manager = setup.Manager;
        var (adapter, result) = await setup.StartAsync(prompt: Prompt, ct: Ct);
        Turn(adapter, result.SessionId, "Четыре.");
        await setup.WaitForEventsAsync(4, Ct);
        Assert.Empty(setup.Renamed());
        Assert.Equal(Prompt, _store.Find(result.SessionId)!.Title);
    }

    [Fact]
    public async Task Продолжение_НаследуетРучноеИмя_ИЕгоФлаг()
    {
        var titler = new FakeSessionTitler();
        var setup = Setup(titler);
        await using var manager = setup.Manager;
        var (_, first) = await setup.StartAsync(prompt: Prompt, ct: Ct);
        await manager.RenameAsync(new(first.SessionId, "Мой проект"), Ct);
        await manager.CloseAsync(new(first.SessionId), Ct);

        var start = manager.StartAsync(setup.StartParams(prompt: "продолжай") with { ResumeSessionId = first.SessionId }, Ct);
        var resumed = await setup.Created.Reader.ReadAsync(Ct);
        resumed.Initialize();
        var second = await start;
        var row = _store.Find(second.SessionId)!;
        Assert.Equal(("Мой проект", true, first.SessionId), (row.Title, row.TitleManual, row.ParentId));
        Turn(resumed, second.SessionId, "Продолжаю.");
        await setup.WaitUntilAsync(() => setup.Events().Count(e => e.SessionId == second.SessionId) == 4, Ct);
        Assert.Empty(titler.TitleRequests); // имя ручное — модель не спрашиваем
    }

    [Fact]
    public void ВыжимкаПереписки_РепликиИОтветы_ПоследнийХод_Лимиты()
    {
        var transcript = new SessionTranscript();
        var at = DateTime.UtcNow;
        transcript.Apply(new UserMessageEvent("s", 1, at, "  первый\nвопрос  "));
        transcript.Apply(new TextDeltaEvent("s", 2, at, "От"));
        transcript.Apply(new TextDeltaEvent("s", 3, at, "вет"));
        transcript.Apply(new TurnEndEvent("s", 4, at, 1, StopReason.EndTurn));
        transcript.Apply(new ToolStartEvent("s", 5, at, "t", "Bash", default));
        transcript.Apply(new TurnEndEvent("s", 6, at, 1, StopReason.EndTurn));

        Assert.Equal("Человек: первый вопрос\nАссистент: Ответ", transcript.Render());
        Assert.Equal("Ответ", transcript.LastTurnText);
        transcript.Apply(new UserMessageEvent("s", 1, at, "второй вопрос"));
        Assert.Equal(string.Empty, transcript.LastTurnText); // новый ход начался — харнес, умерший посреди него, оставит пусто (перенос → микрозапрос)
        Assert.Equal(2, transcript.UserMessages);
        transcript.Apply(new TurnEndEvent("s", 6, at, 1, StopReason.EndTurn)); // умерла без текста
        Assert.Equal(string.Empty, transcript.LastTurnText);
        Assert.Null(transcript.Render(turns: 0));

        for (var i = 0; i < 20; i++)
        {
            transcript.Apply(new UserMessageEvent("s", 7, at, "вопрос " + i));
            transcript.Apply(new TextDeltaEvent("s", 8, at, new string('x', 1000)));
            transcript.Apply(new TurnEndEvent("s", 9, at, 1, StopReason.EndTurn));
        }

        var full = transcript.Render()!;
        Assert.Equal(SessionTranscript.MaxTurns * 2, full.Split('\n').Length);
        Assert.EndsWith("…", full.Split('\n')[^1]);
        Assert.Equal(22, transcript.UserMessages);
    }
}
