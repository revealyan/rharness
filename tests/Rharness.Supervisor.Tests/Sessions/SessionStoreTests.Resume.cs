using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Продолжение и история на настоящем SQLite: resumeSessionId → RunSpec.ResumeId и имя от родителя, ошибки resume, страницы по 500.</summary>
public partial class SessionStoreTests
{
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

        // насос пишет в базу асинхронно — ждём последнее событие (seq 1003: userMessage промпта + processState + 1001 дельт)
        await test.Setup.WaitUntilAsync(() => test.Store.Events(result.SessionId, 1002, 10).Count == 1, Ct);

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

        Assert.Equal(3, pages); // 1 (userMessage) + 1 (processState) + 1001 дельт = 1003 → 500 + 500 + 3
        Assert.Equal(Enumerable.Range(1, 1003).Select(i => (long)i), seen);
    }
}
