using System.Text.Json;
using Microsoft.Data.Sqlite;
using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Storage;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Storage;

/// <summary>
/// Хранилище на настоящем SQLite во временном файле: схема создаётся при открытии, строка сессии — upsert,
/// события — по seq страницами и в wire-формате (читаются обратно тем же union), состояние/время/код выхода —
/// событием, имя — rename, перезапуск с той же базой — всё на месте.
/// </summary>
public class SqliteSessionStoreTests : IDisposable
{
    private static readonly DateTime T0 = new(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "rharness-store-" + Guid.NewGuid().ToString("N"));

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

    private static SessionRecord Record(string id, SessionState state = SessionState.Running, string? Title = null) =>
        new(id, "claude", "claude:oauth", @"C:\work\app", state, T0, Title, "glm-sonnet", PermissionMode.Plan, T0, "h_" + id);

    private static IEnumerable<SessionEvent> Events(string id, int count) =>
        Enumerable.Range(1, count).Select(seq => new TextDeltaEvent(id, seq, T0.AddSeconds(seq), "кусок " + seq));

    [Fact]
    public void Открытие_СоздаётСхему_ПовторноБезИзменений_ФайлВКорне()
    {
        var paths = new FakePathProvider(_root);
        using (var store = SqliteSessionStore.Open(paths))
        {
            Assert.Equal(Path.Combine(_root, SqliteSessionStore.DatabaseFileName), store.DatabaseFile);
            Assert.Empty(store.List());
        }

        using var again = SqliteSessionStore.Open(paths);
        Assert.Equal(StorageSchema.CurrentVersion, Version(again.DatabaseFile));
    }

    [Fact]
    public void БазаОтБолееНовойСборки_Отказ()
    {
        var paths = new FakePathProvider(_root);
        using (var store = SqliteSessionStore.Open(paths))
        {
            Execute(store.DatabaseFile, $"PRAGMA user_version = {StorageSchema.CurrentVersion + 1}");
        }

        Assert.Throws<InvalidOperationException>(() => SqliteSessionStore.Open(paths));
    }

    [Fact]
    public void Сохранение_ВставкаЗатемЗамена_ПоляКругом()
    {
        using var store = SqliteSessionStore.Open(new FakePathProvider(_root));
        store.Save(Record("s_1", Title: "Первый") with { ParentId = "s_0" });
        var saved = store.Find("s_1")!;
        Assert.Equal(("Первый", "glm-sonnet", PermissionMode.Plan, "h_s_1", "s_0"), (saved.Title, saved.Model, saved.PermissionMode, saved.HarnessSessionId, saved.ParentId));
        Assert.Equal((SessionState.Running, T0, T0, null, null), (saved.State, saved.CreatedAt, saved.LastEventAt, saved.ExitCode, saved.EndReason));

        store.Save(saved with { Title = "Переименован", State = SessionState.Idle, Model = "glm-opus" });
        var replaced = store.Find("s_1")!;
        Assert.Equal(("Переименован", SessionState.Idle, "glm-opus"), (replaced.Title, replaced.State, replaced.Model));
        Assert.Single(store.List());
        Assert.Null(store.Find("s_nope"));
    }

    [Fact]
    public void События_ПишутсяПоSeq_ЧитаютсяСтраницами_WireФорматКругом()
    {
        const string id = "s_2";
        using var store = SqliteSessionStore.Open(new FakePathProvider(_root));
        store.Save(Record(id));
        var sent = Events(id, 5).ToArray();
        foreach (var evt in sent)
        {
            store.Append(id, evt, SessionState.Running);
        }

        var page = store.Events(id, afterSeq: 2, limit: 2);
        Assert.Equal(new long[] { 3, 4 }, page.Select(e => e.Seq).ToArray());
        Assert.Equal(Kinds.TextDelta, page[0].Kind);
        var back = JsonSerializer.Deserialize(page[0].Json, ProtocolJson.Wire.SessionEvent);
        Assert.Equal(sent[2], back); // тот же конверт: kind первым, полезная нагрузка плоско
        Assert.StartsWith("""{"kind":"textDelta",""", page[0].Json); // kind первым — так требует union-читатель оболочки; порядок остальных полей не важен
        Assert.Empty(store.Events(id, afterSeq: 5, limit: 10));
        Assert.Empty(store.Events("s_nope", 0, 10));

        var row = store.Find(id)!;
        Assert.Equal((SessionState.Running, T0.AddSeconds(5)), (row.State, row.LastEventAt));
    }

    [Fact]
    public void КонецСессии_СостояниеКодВыходаПричина_ОднойЗаписью()
    {
        const string id = "s_3";
        using var store = SqliteSessionStore.Open(new FakePathProvider(_root));
        store.Save(Record(id));
        store.Append(id, new ProcessStateEvent(id, 7, T0.AddMinutes(1), ProcessState.Exited, null, 137, "kill", "хвост"), SessionState.Exited, 137);
        store.Append(id, new SessionEndEvent(id, 8, T0.AddMinutes(1), SessionEndReason.ProcessExited), SessionState.Exited);

        var row = store.Find(id)!;
        Assert.Equal((SessionState.Exited, 137, SessionEndReason.ProcessExited, T0.AddMinutes(1)), (row.State, row.ExitCode, row.EndReason, row.LastEventAt));
    }

    [Fact]
    public void Список_ПоследниеСверху_Rename_УбитоСупервизоромСтановитсяExited()
    {
        using var store = SqliteSessionStore.Open(new FakePathProvider(_root));
        store.Save(Record("s_old", SessionState.Idle));
        store.Save(Record("s_new", SessionState.Waiting, "Имя") with { CreatedAt = T0, LastEventAt = T0.AddHours(1) });
        store.Save(Record("s_dead", SessionState.Running) with { CreatedAt = T0.AddMinutes(1), LastEventAt = T0.AddMinutes(2) });
        Assert.Equal(new[] { "s_new", "s_dead", "s_old" }, store.List().Select(r => r.Id).ToArray());

        store.SetTitle("s_old", "Старая");
        Assert.Equal("Старая", store.Find("s_old")!.Title);

        store.MarkAllExited();
        Assert.All(store.List(), r => Assert.Equal(SessionState.Exited, r.State));
        Assert.Equal(SessionState.Exited, store.Find("s_new")!.State);
        Assert.Equal(SessionEndReason.ProcessExited, store.Find("s_dead")!.EndReason);
    }

    [Fact]
    public void Перезапуск_ТаБаза_ВсёНаМесте()
    {
        var paths = new FakePathProvider(_root);
        using (var store = SqliteSessionStore.Open(paths))
        {
            store.Save(Record("s_keep", Title: "Сохранённая"));
            foreach (var evt in Events("s_keep", 3))
            {
                store.Append("s_keep", evt, SessionState.Idle);
            }
        }

        using var reopened = SqliteSessionStore.Open(paths);
        var row = reopened.Find("s_keep")!;
        Assert.Equal("Сохранённая", row.Title);
        Assert.Equal(3, reopened.Events("s_keep", 0, 500).Count);
    }

    private static int Version(string file) => Convert.ToInt32(Execute(file, "PRAGMA user_version"));

    private static object? Execute(string file, string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}
