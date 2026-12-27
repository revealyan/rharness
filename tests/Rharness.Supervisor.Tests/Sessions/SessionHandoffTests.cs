using Rharness.Protocol;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Storage;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>
/// Перенос сессии (features 7.3, R0.5c) на настоящем SQLite: закрытая — саммари микрозапросом по переписке из базы → новая с
/// <c>parentId</c>, именем «→ старое» и промптом-саммари в том же проекте; живая — промпт-саммари уходит харнесу, ждём
/// <c>turnEnd</c>, текст хода — саммари, старая закрывается (у безымянной промпт не становится именем); ход идёт — SESSION_BUSY;
/// иной харнес — NOT_SUPPORTED; умерла во время саммари — микрозапрос; без источника — фрагмент переписки.
/// </summary>
public sealed class SessionHandoffTests : IDisposable
{
    private const string FirstPrompt = "Первый вопрос";

    private const string AiName = "Имя от модели"; // фейковый источник называет первую сессию после первого хода

    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "rharness-handoff-" + Guid.NewGuid().ToString("N"));

    private readonly SqliteSessionStore _store;

    public SessionHandoffTests() => _store = SqliteSessionStore.Open(new FakePathProvider(_root));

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

    /// <summary>Сессия «Первый вопрос» с ответом «Ответ», свободная (ход кончился, имя от модели получено — если источник есть).</summary>
    private static async Task<(FakeHarnessAdapter Adapter, SessionStartResult Result)> LiveIdleAsync(SessionsTestSetup setup, FakeSessionTitler? titler)
    {
        var (adapter, result) = await setup.StartAsync(prompt: FirstPrompt, ct: Ct);
        Turn(adapter, result.SessionId, "Ответ");
        await setup.WaitUntilAsync(() => setup.Events().Count(e => e.SessionId == result.SessionId) == 4, Ct);
        if (titler is not null)
        {
            await setup.WaitUntilAsync(() => setup.Renamed().Count == 1, Ct);
        }

        return (adapter, result);
    }

    [Fact]
    public async Task Закрытая_СаммариИзБазы_НоваяСParentIdИменемИПромптом_ТотЖеПроект()
    {
        var titler = new FakeSessionTitler();
        var setup = Setup(titler);
        await using var manager = setup.Manager;
        var (_, first) = await LiveIdleAsync(setup, titler);
        await manager.CloseAsync(new(first.SessionId), Ct);

        var handoff = manager.HandoffAsync(new(first.SessionId, "claude"), Ct); // тот же харнес явно — допустимо
        var secondAdapter = await setup.Created.Reader.ReadAsync(Ct);
        secondAdapter.Initialize();
        var result = await handoff;

        Assert.NotEqual(first.SessionId, result.SessionId);
        Assert.Equal((SessionsTestSetup.ProjectPath, (string?)null), (secondAdapter.Spec!.WorkingDirectory, secondAdapter.Spec.ResumeId));
        Assert.StartsWith("Продолжаешь сессию «" + AiName + "»: Цель: проверить перенос.", secondAdapter.Spec.Prompt);
        var request = Assert.Single(titler.SummaryRequests);
        Assert.Equal((SessionsTestSetup.OAuthAccountId, "glm-test", "Человек: Первый вопрос\nАссистент: Ответ"), (request.AccountId, request.Model, request.Transcript));
        var row = _store.Find(result.SessionId)!;
        Assert.Equal(("→ " + AiName, first.SessionId, SessionsTestSetup.OAuthAccountId), (row.Title, row.ParentId, row.AccountId));
        Assert.Equal((AiName, SessionEndReason.Closed), (_store.Find(first.SessionId)!.Title, _store.Find(first.SessionId)!.EndReason));
        Assert.Equal(2, manager.List().Count);
        Assert.Single(setup.Renamed()); // имя «→ …» готово — модель не спрашивали
    }

    [Fact]
    public async Task Живая_ПромптСаммариХарнесу_ДоХода_ТекстХодаСаммари_СтараяЗакрыта()
    {
        var titler = new FakeSessionTitler();
        var setup = Setup(titler);
        await using var manager = setup.Manager;
        var (first, started) = await LiveIdleAsync(setup, titler);

        var handoff = manager.HandoffAsync(new(started.SessionId), Ct);
        await setup.WaitUntilAsync(() => first.Messages.Count == 1, Ct); // первый промпт ушёл в спеке запуска — здесь только саммари
        Assert.Equal(SessionManager.HandoffSummaryPrompt, first.Messages[0]); // промпт-саммари — харнесу, а не микрозапрос
        Turn(first, started.SessionId, "Цель: перенести. Сделано: всё."); // харнес сделал саммари одним ходом

        var secondAdapter = await setup.Created.Reader.ReadAsync(Ct);
        secondAdapter.Initialize();
        var result = await handoff;

        Assert.Contains(setup.Events(), e => e is UserMessageEvent { Text: SessionManager.HandoffSummaryPrompt } user && user.SessionId == started.SessionId); // реплика — в транскрипте старой, перед ответом
        Assert.Equal("Продолжаешь сессию «" + AiName + "»: Цель: перенести. Сделано: всё.", secondAdapter.Spec!.Prompt);
        Assert.Empty(titler.SummaryRequests); // микрозапроса не было — саммари сделал сам харнес
        var row = _store.Find(result.SessionId)!;
        Assert.Equal(("→ " + AiName, started.SessionId), (row.Title, row.ParentId));
        Assert.Equal(SessionEndReason.Closed, _store.Find(started.SessionId)!.EndReason);
        Assert.True(first.Disposed);
        Assert.Equal(SessionState.Exited, manager.List().Single(s => s.SessionId == started.SessionId).State);
        Assert.Single(setup.Renamed()); // имя «→ …» готово — модель не спрашивали
    }

    [Fact]
    public async Task Живая_Безымянная_ПромптСаммариНеСтанетИменем_НовуюЗовутБезымянной()
    {
        var setup = Setup();
        await using var manager = setup.Manager;
        var (first, started) = await setup.StartAsync(ct: Ct); // без промпта — без имени

        var handoff = manager.HandoffAsync(new(started.SessionId), Ct);
        await setup.WaitUntilAsync(() => first.Messages.Count == 1, Ct);
        Assert.Null(_store.Find(started.SessionId)!.Title); // промпт-саммари не стал именем старой
        Turn(first, started.SessionId, "Переписки не было.");

        var secondAdapter = await setup.Created.Reader.ReadAsync(Ct);
        secondAdapter.Initialize();
        var result = await handoff;

        Assert.StartsWith("Продолжаешь сессию «" + SessionManager.UntitledName + "»: Переписки не было.", secondAdapter.Spec!.Prompt);
        Assert.Equal("→ " + SessionManager.UntitledName, _store.Find(result.SessionId)!.Title);
    }

    [Fact]
    public async Task Живая_ХодИдёт_SessionBusy_СессияНеТронута()
    {
        var setup = Setup();
        await using var manager = setup.Manager;
        var (adapter, result) = await setup.StartAsync(prompt: FirstPrompt, ct: Ct); // первый ход идёт

        var error = await SessionAssert.ErrorOf(manager.HandoffAsync(new(result.SessionId), Ct));
        Assert.Equal((int)RpcErrorCode.SessionBusy, error.Code);
        Assert.Equal(FirstPrompt, adapter.Spec!.Prompt); // ход по нему идёт
        Assert.Empty(adapter.Messages); // промпт-саммари не уходил
        Assert.Single(manager.List());
    }

    [Fact]
    public async Task ИнойХарнес_NotSupported_Незнакомая_SessionNotFound()
    {
        var setup = Setup();
        await using var manager = setup.Manager;
        var (_, first) = await LiveIdleAsync(setup, null);
        await manager.CloseAsync(new(first.SessionId), Ct);

        var unsupported = await SessionAssert.ErrorOf(manager.HandoffAsync(new(first.SessionId, "codex"), Ct));
        Assert.Equal((int)RpcErrorCode.NotSupported, unsupported.Code);
        Assert.Contains("\"feature\":\"handoff:codex\"", unsupported.Data!.Value.GetRawText());

        var unknown = await SessionAssert.ErrorOf(manager.HandoffAsync(new("s_nope"), Ct));
        Assert.Equal((int)RpcErrorCode.SessionNotFound, unknown.Code);
        Assert.Single(manager.List()); // ничего не стартовало
    }

    [Fact]
    public async Task Живая_УмерлаВоВремяСаммари_МикрозапросПоПереписке()
    {
        var titler = new FakeSessionTitler();
        var setup = Setup(titler);
        await using var manager = setup.Manager;
        var (first, started) = await LiveIdleAsync(setup, titler);

        var handoff = manager.HandoffAsync(new(started.SessionId), Ct);
        await setup.WaitUntilAsync(() => first.Messages.Count == 1, Ct); // промпт-саммари ушёл харнесу — ход идёт
        first.Die(1, "boom");

        var secondAdapter = await setup.Created.Reader.ReadAsync(Ct);
        secondAdapter.Initialize();
        var result = await handoff;

        Assert.StartsWith("Продолжаешь сессию «" + AiName + "»: " + titler.SummaryAnswer, secondAdapter.Spec!.Prompt);
        Assert.Equal("Человек: Первый вопрос\nАссистент: Ответ", Assert.Single(titler.SummaryRequests).Transcript);
        Assert.Equal(started.SessionId, _store.Find(result.SessionId)!.ParentId);
    }

    [Fact]
    public async Task ПереносПеренесённой_СтрелкаВИмениНеРастёт()
    {
        var setup = Setup();
        await using var manager = setup.Manager;
        var (_, first) = await LiveIdleAsync(setup, null);
        await manager.CloseAsync(new(first.SessionId), Ct);
        var firstHandoff = manager.HandoffAsync(new(first.SessionId), Ct);
        (await setup.Created.Reader.ReadAsync(Ct)).Initialize();
        var second = await firstHandoff;
        Assert.Equal("→ " + FirstPrompt, _store.Find(second.SessionId)!.Title);
        await manager.CloseAsync(new(second.SessionId), Ct);

        var secondHandoff = manager.HandoffAsync(new(second.SessionId), Ct); // живая находка: цепочка давала «→ → имя»
        var thirdAdapter = await setup.Created.Reader.ReadAsync(Ct);
        thirdAdapter.Initialize();
        var third = await secondHandoff;

        Assert.Equal("→ " + FirstPrompt, _store.Find(third.SessionId)!.Title);
        Assert.StartsWith("Продолжаешь сессию «" + FirstPrompt + "»:", thirdAdapter.Spec!.Prompt);
        Assert.Equal(second.SessionId, _store.Find(third.SessionId)!.ParentId);
    }

    [Fact]
    public async Task БезИсточника_ФрагментПерепискиКакСаммари()
    {
        var setup = Setup();
        await using var manager = setup.Manager;
        var (_, first) = await LiveIdleAsync(setup, null);
        await manager.CloseAsync(new(first.SessionId), Ct);

        var handoff = manager.HandoffAsync(new(first.SessionId), Ct);
        var secondAdapter = await setup.Created.Reader.ReadAsync(Ct);
        secondAdapter.Initialize();
        await handoff;

        Assert.Equal("Продолжаешь сессию «" + FirstPrompt + "»: Саммари сделать не удалось — фрагмент переписки:\nЧеловек: Первый вопрос\nАссистент: Ответ", secondAdapter.Spec!.Prompt);
    }
}
