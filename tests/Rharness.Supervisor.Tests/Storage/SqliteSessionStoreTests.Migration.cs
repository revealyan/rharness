using Microsoft.Data.Sqlite;
using Rharness.Protocol;
using Rharness.Supervisor.Storage;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Storage;

/// <summary>Схема v1 (R0.5a) → v2 (R0.3): база, созданная прошлой сборкой, открывается — таблица проектов и колонки архива/проекта
/// добавляются, строки сессий на месте; повторное открытие — без изменений.</summary>
public partial class SqliteSessionStoreTests
{
    [Fact]
    public void БазаV1_ОбновляетсяДоV2_СтрокиНаМесте_ПроектыПоявились()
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
                    parent_session_id TEXT, exit_code INTEGER, end_reason TEXT
                )
                """);
            Exec(connection, "INSERT INTO sessions (id, harness, account_id, project_path, title, state, created_at, harness_session_id) VALUES ('s_old', 'claude', 'claude:oauth', 'C:\\work\\app', 'Старая', 'exited', '2026-12-26T10:00:00.000Z', 'h_old')");
            Exec(connection, "PRAGMA user_version = 1");
        }

        Assert.Equal(1, Version(file));
        using (var store = SqliteSessionStore.Open(paths))
        {
            Assert.Equal(StorageSchema.CurrentVersion, Version(file));
            var old = store.Find("s_old")!;
            Assert.Equal(("Старая", (DateTime?)null, (string?)null), (old.Title, old.ArchivedAt, old.ProjectId));
            Assert.Single(store.List());

            var project = new ProjectRecord("p_1", "app", @"C:\work\app", T0);
            store.SaveProject(project);
            store.Save(old with { ProjectId = "p_1", ArchivedAt = T0 });
            store.SetArchived("s_old", null);
            var bound = store.Find("s_old")!;
            Assert.Equal(("p_1", (DateTime?)null), (bound.ProjectId, bound.ArchivedAt));
            store.RemoveProject("p_1");
            Assert.Null(store.Find("s_old")!.ProjectId);
        }

        using var again = SqliteSessionStore.Open(paths);
        Assert.Equal(StorageSchema.CurrentVersion, Version(file));
        Assert.Single(again.List());
        Assert.Empty(again.ListProjects());
    }

    private static void Exec(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
