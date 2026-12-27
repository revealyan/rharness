using Microsoft.Data.Sqlite;
using Rharness.Protocol;
using Rharness.Supervisor.Storage;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Storage;

/// <summary>Схема v14 (R0.8b) → v15 (R0.5c): колонка <c>title_manual</c> добавляется, старые строки читаются с «не ручное»;
/// rename пишет флаг, reopen — флаг на месте; имя от модели флаг не ставит.</summary>
public partial class SqliteSessionStoreTests
{
    [Fact]
    public void БазаV14_ОбновляетсяДоV15_ФлагРучногоИмениКругом()
    {
        var paths = new FakePathProvider(_root);
        var file = Path.Combine(_root, SqliteSessionStore.DatabaseFileName);
        Directory.CreateDirectory(_root);
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString()))
        {
            connection.Open();
            Exec(connection, """
                CREATE TABLE sessions (
                    id TEXT PRIMARY KEY, harness TEXT NOT NULL, account_id TEXT NOT NULL, project_path TEXT NOT NULL, title TEXT, model TEXT,
                    permission_mode TEXT, state TEXT NOT NULL, created_at TEXT NOT NULL, last_event_at TEXT, harness_session_id TEXT,
                    parent_session_id TEXT, exit_code INTEGER, end_reason TEXT, source TEXT, archived_at TEXT, project_id TEXT
                )
                """);
            Exec(connection, "INSERT INTO sessions (id, harness, account_id, project_path, title, state, created_at, harness_session_id) VALUES ('s_old', 'claude', 'claude:apiKey', 'C:\\work\\app', 'Старая', 'exited', '2026-12-26T10:00:00.000Z', 'h_old')");
            Exec(connection, "PRAGMA user_version = 14");
        }

        Assert.Equal(14, Version(file));
        using (var store = SqliteSessionStore.Open(paths))
        {
            Assert.Equal(StorageSchema.CurrentVersion, Version(file));
            Assert.False(store.Find("s_old")!.TitleManual); // до R0.5c ручных имён не отличали — считаем автоматическими

            store.SetTitle("s_old", "От модели");
            Assert.False(store.Find("s_old")!.TitleManual);
            store.SetTitle("s_old", "От человека", manual: true);
            Assert.Equal(("От человека", true), (store.Find("s_old")!.Title, store.Find("s_old")!.TitleManual));

            store.Save(store.Find("s_old")! with { Title = "Save с флагом" }); // полная замена строки флаг сохраняет
            Assert.True(store.Find("s_old")!.TitleManual);
            store.Save(store.Find("s_old")! with { TitleManual = false, Title = "Снова авто" });
            Assert.False(store.Find("s_old")!.TitleManual);
        }

        using var again = SqliteSessionStore.Open(paths);
        Assert.Equal(("Снова авто", false), (again.Find("s_old")!.Title, again.Find("s_old")!.TitleManual));
        again.SetTitle("s_old", "Ручное после reopen", manual: true);
        Assert.True(again.Find("s_old")!.TitleManual);
    }
}
