using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Storage;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Storage;

/// <summary>
/// <c>storage/*</c> на настоящем SQLite во временном каталоге: статистика по состояниям, чистка закрытых старше N дней
/// (живые и свежие остаются, dryRun ничего не удаляет, события каскадом), экспорт JSONL читается RpcFraming построчно,
/// вакуум, очистка всего, кроме живых, — только с подтверждением.
/// </summary>
public class StorageAdminTests : IDisposable
{
    private static readonly DateTime T0 = new(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc);

    /// <summary>«Сейчас» для тестов: T0 + 30 дней.</summary>
    private static readonly DateTime Now = T0.AddDays(30);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "rharness-admin-" + Guid.NewGuid().ToString("N"));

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

    private sealed class Opened : IDisposable
    {
        public SqliteSessionStore Store { get; }

        public StorageAdmin Admin { get; }

        public Opened(string root)
        {
            Store = SqliteSessionStore.Open(new FakePathProvider(root));
            Admin = new StorageAdmin(Store, root, new SystemFileSystem());
        }

        public void Dispose() => Store.Dispose();
    }

    /// <summary>База с пятью строками: живая, две закрытые (старая и свежая), умершая старая, импортированная старая; по 2 события.</summary>
    private static Opened Seed(string root)
    {
        var opened = new Opened(root);
        Save(opened.Store, "s_live", SessionState.Running, null, Now.AddDays(-1));
        Save(opened.Store, "s_closed_old", SessionState.Exited, SessionEndReason.Closed, T0);
        Save(opened.Store, "s_died_old", SessionState.Exited, SessionEndReason.ProcessExited, T0.AddHours(1));
        Save(opened.Store, "s_closed_new", SessionState.Exited, SessionEndReason.Closed, Now.AddDays(-2));
        Save(opened.Store, "s_imported", SessionState.Exited, null, T0.AddHours(2), SessionSource.Imported);
        return opened;
    }

    private static void Save(SqliteSessionStore store, string id, SessionState state, SessionEndReason? reason, DateTime lastEventAt, SessionSource? source = null)
    {
        store.Save(new SessionRecord(id, "claude", "claude:oauth", @"C:\work\app", state, lastEventAt.AddHours(-1),
            Title: id, Model: "glm-test", LastEventAt: lastEventAt, HarnessSessionId: "h_" + id, EndReason: reason, Source: source));
        foreach (var evt in new[] { 1, 2 }.Select(seq => (SessionEvent)new TextDeltaEvent(id, seq, lastEventAt.AddSeconds(seq), "кусок " + seq)))
        {
            store.Append(id, evt, state);
        }
    }

    [Fact]
    public void Статистика_СчётчикиПоСостояниям_События_СамоеСтарое_РазмерБазы()
    {
        using var test = Seed(_root);
        var stats = test.Admin.Stats();

        Assert.Equal(test.Store.DatabaseFile, stats.DbPath);
        Assert.Equal((1, 2, 2), (stats.Sessions.Live, stats.Sessions.Closed, stats.Sessions.Exited)); // умершая и импортированная — в exited
        Assert.Equal(10, stats.Events);
        Assert.Equal(T0.AddSeconds(1), stats.OldestEventAt);
        Assert.True(stats.DbSizeBytes > 0);
    }

    [Fact]
    public void Статистика_ПустаяБаза_НулейБезСтарогоСобытия()
    {
        using var test = new Opened(_root);
        var stats = test.Admin.Stats();
        Assert.Equal(((0, 0, 0), 0L, (DateTime?)null), ((stats.Sessions.Live, stats.Sessions.Closed, stats.Sessions.Exited), stats.Events, stats.OldestEventAt));
    }

    [Fact]
    public void Чистка_СтарыеЗакрытыеУдаляются_ЖивыеИСвежиеОстаются_СобытияКаскадом()
    {
        using var test = Seed(_root);

        var pruned = test.Admin.Prune(new(7), Now);

        Assert.Equal((3, 6L, false), (pruned.DeletedSessions, pruned.DeletedEvents, pruned.DryRun));
        Assert.Equal(["s_closed_new", "s_live"], test.Store.List().Select(r => r.Id).Order().ToArray());
        Assert.Equal(4, test.Store.CountAll().Events);
        Assert.Empty(test.Store.Events("s_closed_old", 0, 10));
    }

    [Fact]
    public void Чистка_DryRun_СчитаетНоНичегоНеУдаляет()
    {
        using var test = Seed(_root);

        var dry = test.Admin.Prune(new(7, DryRun: true), Now);

        Assert.Equal((3, 6L, true), (dry.DeletedSessions, dry.DeletedEvents, dry.DryRun));
        Assert.Equal(5, test.Store.List().Count);
        Assert.Equal(10, test.Store.CountAll().Events);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3651)]
    public void Чистка_ДниВнеДиапазона_InvalidParams(int days)
    {
        using var test = Seed(_root);
        var error = Assert.Throws<RpcException>(() => test.Admin.Prune(new(days), Now));
        Assert.Equal(("olderThanDays", "outOfRange"), (error.Error.Data!.Value.GetProperty("field").GetString(), error.Error.Data.Value.GetProperty("reason").GetString()));
    }

    [Fact]
    public void Экспорт_ФайлВExports_СтрокаСессииПлюсСобытияПоSeq_ЧитаетсяRpcFraming()
    {
        using var test = Seed(_root);

        var exported = test.Admin.Export("s_closed_new", Now);

        Assert.Equal(Path.Combine(test.Admin.ExportsDirectory, "s_closed_new-2027-01-25.jsonl"), exported.Path);
        Assert.Equal(2, exported.Events);

        // каждая строка — JSON-объект, как кадр канала; первая — сессия, дальше события по seq теми же конвертами
        var lines = File.ReadAllLines(exported.Path);
        Assert.Equal(3, RpcFraming.DecodeAll(File.ReadAllText(exported.Path)).Count);
        using var head = JsonDocument.Parse(lines[0]);
        Assert.Equal("session", head.RootElement.GetProperty("type").GetString());
        var session = head.RootElement.GetProperty("session").Deserialize(ProtocolJson.Wire.SessionInfo)!;
        Assert.Equal(("s_closed_new", SessionState.Exited, SessionEndReason.Closed, "s_closed_new"), (session.SessionId, session.State, session.EndReason, session.Title));
        Assert.Equal(new long[] { 1, 2 }, lines.Skip(1).Select(l => JsonDocument.Parse(l).RootElement.GetProperty("seq").GetInt64()).ToArray());
        Assert.All(lines.Skip(1), line => Assert.StartsWith("""{"kind":"textDelta",""", line));
    }

    [Fact]
    public void Экспорт_НезнакомаяСессия_SessionNotFound_ПустойId_InvalidParams()
    {
        using var test = Seed(_root);
        var notFound = Assert.Throws<RpcException>(() => test.Admin.Export("s_nope", Now));
        Assert.Equal((int)RpcErrorCode.SessionNotFound, notFound.Error.Code);
        Assert.Contains("\"sessionId\":\"s_nope\"", notFound.Error.Data!.Value.GetRawText());

        var missing = Assert.Throws<RpcException>(() => test.Admin.Export("", Now));
        Assert.Equal((int)RpcErrorCode.InvalidParams, missing.Error.Code);
    }

    [Fact]
    public void Очистка_ТолькоСПодтверждением_ВСёмКромеЖивых_ПотомВакуум()
    {
        using var test = Seed(_root);

        var refused = Assert.Throws<RpcException>(() => test.Admin.Clear(new(Confirm: false)));
        Assert.Contains("\"confirm\"", refused.Error.Data!.Value.GetRawText());

        var cleared = test.Admin.Clear(new(Confirm: true));
        Assert.Equal((4, 8L), (cleared.DeletedSessions, cleared.DeletedEvents));
        Assert.Equal("s_live", Assert.Single(test.Store.List()).Id);

        Assert.NotNull(test.Admin.Vacuum());
        Assert.Equal(2, test.Store.CountAll().Events);
    }
}
