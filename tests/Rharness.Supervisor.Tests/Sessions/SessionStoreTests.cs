using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Storage;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Блок Sessions на настоящем SQLite во временном каталоге: строка сессии, события в базе, перезапуск менеджера
/// с той же базой, продолжение (<c>resumeSessionId</c> → <c>RunSpec.ResumeId</c>), история страницами, имя.</summary>
public class SessionStoreTests : IDisposable
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "rharness-sessions-" + Guid.NewGuid().ToString("N"));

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

    private sealed class Stored : IDisposable
    {
        public SqliteSessionStore Store { get; }

        public SessionsTestSetup Setup { get; }

        public Stored(string root, Func<FakeHarnessAdapter>? adapterFactory = null)
        {
            Store = SqliteSessionStore.Open(new FakePathProvider(root));
            Setup = new SessionsTestSetup(adapterFactory: adapterFactory, store: Store);
        }

        public void Dispose() => Store.Dispose();
    }

    private Stored Open(Func<FakeHarnessAdapter>? adapterFactory = null) => new(_root, adapterFactory);

    [Fact]
    public async Task Старт_СтрокаВБазеПослеInit_ИмяИзПромпта_IdХарнесаИМодельИзInit()
    {
        using var test = Open();
        var (_, result) = await test.Setup.StartAsync(prompt: "Привет мир", ct: Ct);

        var row = test.Store.Find(result.SessionId)!;
        Assert.Equal(("Привет мир", "h_1", "glm-test", SessionState.Running), (row.Title, row.HarnessSessionId, row.Model, row.State));
        Assert.Equal((PermissionMode.Default, "claude", Project()), (row.PermissionMode, row.Harness, row.ProjectPath));
        Assert.Null(row.ParentId);

        var (_, unnamed) = await test.Setup.StartAsync(ct: Ct); // без промпта — имени нет
        Assert.Null(test.Store.Find(unnamed.SessionId)!.Title);
        await test.Setup.Manager.SendMessageAsync(new(unnamed.SessionId, "Второй вопрос"), Ct);
        Assert.Equal("Второй вопрос", test.Store.Find(unnamed.SessionId)!.Title); // имя из первого сообщения
    }

    [Fact]
    public async Task События_ПопадаютВБазуПоПорядку_СостояниеИКодВыходаОбновляются()
    {
        using var test = Open();
        var (adapter, result) = await test.Setup.StartAsync(prompt: "ход", ct: Ct);
        adapter.Emit(new TextDeltaEvent(result.SessionId, 0, default, "Готово"));
        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 5, StopReason.EndTurn));
        adapter.Die(7, "fatal");
        var channel = await test.Setup.WaitForEventsAsync(5, Ct);

        var stored = test.Store.Events(result.SessionId, 0, 100);
        Assert.Equal(channel.Select(e => (e.Seq, e.Kind)), stored.Select(e => (e.Seq, e.Kind)));
        var row = test.Store.Find(result.SessionId)!;
        Assert.Equal((SessionState.Exited, 7, SessionEndReason.ProcessExited), (row.State, row.ExitCode, row.EndReason));
        Assert.Equal(stored[^1].At, row.LastEventAt);
    }

    [Fact]
    public async Task ПерезапускМенеджера_ТаБаза_СписокНаМесте_ИсторияИRename_ЗакрытаяОстаётся()
    {
        var (id, events) = await RunAndCloseAsync();
        using var test = Open(); // новый менеджер (память пуста), та же база
        await using (test.Setup.Manager)
        {
            var listed = Assert.Single(test.Setup.Manager.List());
            Assert.Equal((SessionState.Exited, SessionEndReason.Closed, "Первый вопрос"), (listed.State, listed.EndReason, listed.Title));
            Assert.Equal(id, listed.SessionId);
            Assert.Null(listed.Pid);

            var history = await test.Setup.Manager.HistoryAsync(new(id), Ct);
            Assert.Equal(events.Select(e => e.Kind), history.Events.Select(e => e.Kind));
            Assert.Null(history.NextAfterSeq);

            await test.Setup.Manager.RenameAsync(new(id, "  Переименована  "), Ct);
            Assert.Equal("Переименована", test.Setup.Manager.List()[0].Title);
            Assert.Equal("Переименована", test.Store.Find(id)!.Title);

            var unknown = await SessionAssert.ErrorOf(test.Setup.Manager.HistoryAsync(new("s_nope"), Ct));
            Assert.Equal((int)RpcErrorCode.SessionNotFound, unknown.Code);
        }
    }

    [Fact]
    public async Task Продолжить_ResumeIdВСпеке_ИмяОтРодителя_ParentId()
    {
        var (parentId, _) = await RunAndCloseAsync();
        using var test = Open();
        await using var manager = test.Setup.Manager;

        var start = manager.StartAsync(test.Setup.StartParams(prompt: "продолжай") with { ResumeSessionId = parentId }, Ct);
        var adapter = await test.Setup.Created.Reader.ReadAsync(Ct);
        adapter.Initialize();
        var resumed = await start;

        Assert.Equal("h_1", adapter.Spec!.ResumeId); // id харнеса из init родителя — то, что уйдёт в --resume
        Assert.Equal("продолжай", adapter.Spec.Prompt);
        var row = test.Store.Find(resumed.SessionId)!;
        Assert.Equal(("Первый вопрос", parentId), (row.Title, row.ParentId));
        Assert.Equal(2, manager.List().Count);
    }

    [Fact]
    public async Task Продолжить_Ошибки_НезнакомаяБезПромптаБезCap()
    {
        var (parentId, _) = await RunAndCloseAsync();
        using var plain = Open();
        var unknown = await SessionAssert.ErrorOf(plain.Setup.Manager.StartAsync(plain.Setup.StartParams(prompt: "продолжай") with { ResumeSessionId = "s_nope" }, Ct));
        Assert.Equal((int)RpcErrorCode.SessionNotFound, unknown.Code);

        var noPrompt = await SessionAssert.ErrorOf(plain.Setup.Manager.StartAsync(plain.Setup.StartParams() with { ResumeSessionId = parentId }, Ct));
        Assert.Equal((int)RpcErrorCode.InvalidParams, noPrompt.Code);
        Assert.Contains("\"field\":\"prompt\"", noPrompt.Data!.Value.GetRawText());
        await plain.Setup.Manager.DisposeAsync();

        using var noCap = Open(() => new FakeHarnessAdapter { Capabilities = Capabilities.None });
        var unsupported = await SessionAssert.ErrorOf(noCap.Setup.Manager.StartAsync(noCap.Setup.StartParams(prompt: "продолжай") with { ResumeSessionId = parentId }, Ct));
        Assert.Equal((int)RpcErrorCode.NotSupported, unsupported.Code);
        Assert.Contains("\"feature\":\"resume\"", unsupported.Data!.Value.GetRawText());
        await noCap.Setup.Manager.DisposeAsync();
    }

    [Fact]
    public async Task История_СтраницыПо500()
    {
        using var test = Open();
        var (adapter, result) = await test.Setup.StartAsync(prompt: "много", ct: Ct);
        for (var i = 0; i < 1001; i++)
        {
            adapter.Emit(new TextDeltaEvent(result.SessionId, 0, default, "к" + i));
        }

        // насос пишет в базу асинхронно — ждём последнее событие (seq 1002)
        await test.Setup.WaitUntilAsync(() => test.Store.Events(result.SessionId, 1001, 10).Count == 1, Ct);

        var seen = new List<long>();
        long? after = null;
        var pages = 0;
        do
        {
            var page = await test.Setup.Manager.HistoryAsync(new(result.SessionId, after), Ct);
            seen.AddRange(page.Events.Select(e => e.Seq));
            after = page.NextAfterSeq;
            pages++;
        }
        while (after is not null);

        Assert.Equal(3, pages); // 1 (processState) + 1001 дельт = 1002 → 500 + 500 + 2
        Assert.Equal(Enumerable.Range(1, 1002).Select(i => (long)i), seen);
    }

    private static string Project() => SessionsTestSetup.ProjectPath;

    /// <summary>Сессия «Первый вопрос» с двумя событиями, закрытая через session/close — как её оставил прошлый супервизор.</summary>
    private async Task<(string Id, SessionEvent[] Events)> RunAndCloseAsync()
    {
        using var test = Open();
        var (adapter, result) = await test.Setup.StartAsync(prompt: "Первый вопрос", ct: Ct);
        adapter.Emit(new TextDeltaEvent(result.SessionId, 0, default, "Ответ"));
        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 5, StopReason.EndTurn));
        await test.Setup.WaitForEventsAsync(3, Ct);
        await test.Setup.Manager.CloseAsync(new(result.SessionId), Ct);
        var events = test.Store.Events(result.SessionId, 0, 100).Select(e => (SessionEvent)System.Text.Json.JsonSerializer.Deserialize(e.Json, ProtocolJson.Wire.SessionEvent)!).ToArray();
        await test.Setup.Manager.DisposeAsync();
        return (result.SessionId, events);
    }
}
