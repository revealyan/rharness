using Rharness.Protocol;
using Rharness.Supervisor.Storage;
using Rharness.Supervisor.Tests.Harnesses;
using TaskStatus = Rharness.Protocol.TaskStatus;

namespace Rharness.Supervisor.Tests.Storage;

/// <summary>
/// Задачи стикера (features 3.4, миграция 12): таблица <c>session_tasks</c> перезаписывается целиком, порядок — как у харнеса,
/// источник и <c>updatedAt</c> (максимум по строкам) восстанавливаются; шаги миграции идут по возрастанию — база версии 1
/// (R0.5a) при открытии получает <c>session_tasks</c>.
/// </summary>
public partial class SqliteSessionStoreTests
{
    [Fact]
    public void Задачи_ПишутсяЦеликом_ПорядокИсточникИМоментКругом()
    {
        const string id = "s_tasks";
        using var store = SqliteSessionStore.Open(new FakePathProvider(_root));
        store.Save(Record(id));
        Assert.Empty(store.LoadTasks(id).Tasks); // стикера не было
        Assert.Null(store.LoadTasks(id).Source);

        var tasks = new SessionTask[]
        {
            new("2", "beta", TaskStatus.InProgress, T0.AddSeconds(3), "Делаю beta"),
            new("1", "alpha", TaskStatus.Completed, T0.AddSeconds(2)),
        };
        store.SaveTasks(id, tasks, TaskSource.Task, T0.AddSeconds(3));
        var loaded = store.LoadTasks(id);
        Assert.Equal(tasks, loaded.Tasks);
        Assert.Equal((TaskSource.Task, T0.AddSeconds(3)), (loaded.Source, loaded.UpdatedAt));

        // повторная запись — замена, а не добавление; TodoWrite-источник тоже пишется
        store.SaveTasks(id, [new("1", "gamma", TaskStatus.Pending, T0.AddSeconds(9), "gamma")], TaskSource.Todo, T0.AddSeconds(9));
        loaded = store.LoadTasks(id);
        Assert.Equal(("gamma", TaskSource.Todo, T0.AddSeconds(9), "gamma"), (loaded.Tasks[0].Content, loaded.Source, loaded.UpdatedAt, loaded.Tasks[0].ActiveForm));

        // пустой список — строки удалены; без строк источник и момент не восстанавливаются (стикера нет)
        store.SaveTasks(id, [], TaskSource.Todo, null);
        var cleared = store.LoadTasks(id);
        Assert.Equal((0, (TaskSource?)null, (DateTime?)null), (cleared.Tasks.Count, cleared.Source, cleared.UpdatedAt));
        Assert.Empty(store.LoadTasks("s_nope").Tasks);
    }

    [Fact]
    public void Миграция_БазаВерсии1_ПолучаетЗадачи_ШагиПоВозрастанию()
    {
        var paths = new FakePathProvider(_root);
        Directory.CreateDirectory(paths.Root);
        var file = Path.Combine(paths.Root, SqliteSessionStore.DatabaseFileName);
        using (var connection = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString()))
        {
            connection.Open();
            // база R0.5a: только первый шаг, user_version = 1
            foreach (var statement in StorageSchema.Steps[0].Statements)
            {
                using var command = connection.CreateCommand();
                command.CommandText = statement;
                command.ExecuteNonQuery();
            }

            using var version = connection.CreateCommand();
            version.CommandText = "PRAGMA user_version = 1";
            version.ExecuteNonQuery();
        }

        Assert.Equal([1, 2, 12, 13, 14, 15], StorageSchema.Pending(0).Select(s => s.Version).ToArray()); // 13 — source (R0.3b); 15 — title_manual (R0.5c)
        Assert.Equal([12, 13, 14, 15], StorageSchema.Pending(2).Select(s => s.Version).ToArray()); // 14 — mcp_servers (R0.8b)
        Assert.Empty(StorageSchema.Pending(StorageSchema.CurrentVersion));

        using var store = SqliteSessionStore.Open(paths);
        Assert.Equal(StorageSchema.CurrentVersion, Version(store.DatabaseFile));
        Assert.Equal(1L, Execute(file, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'session_tasks'"));
        store.Save(Record("s_m"));
        store.SaveTasks("s_m", [new("1", "alpha", TaskStatus.Pending, T0)], TaskSource.Task, T0);
        Assert.Equal("alpha", store.LoadTasks("s_m").Tasks[0].Content);
    }
}
