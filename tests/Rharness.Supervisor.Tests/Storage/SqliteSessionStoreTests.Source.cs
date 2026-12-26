using Rharness.Protocol;
using Rharness.Supervisor.Storage;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Storage;

/// <summary>R0.3b: колонка <c>source</c> — миграция базы схемы 1 (R0.5) на схему 2 без потери строк; импортированная строка читается с <c>imported</c>.</summary>
public partial class SqliteSessionStoreTests
{
    [Fact]
    public void БазаСхемы1_МигрируетНаТекущую_СтрокиНаМесте_SourceПуст()
    {
        var paths = new FakePathProvider(_root);
        var file = Path.Combine(_root, SqliteSessionStore.DatabaseFileName);
        Directory.CreateDirectory(_root);
        new FileStream(file, FileMode.Create, FileAccess.ReadWrite).Dispose(); // пустой файл — уже валидная пустая база
        foreach (var statement in StorageSchema.CreateStatements)
        {
            Execute(file, statement);
        }

        Execute(file, $"PRAGMA user_version = 1");
        Execute(file, """
            INSERT INTO sessions (id, harness, account_id, project_path, title, state, created_at, harness_session_id, end_reason)
            VALUES ('s_old', 'claude', 'claude:oauth', 'C:\work\app', 'Старая', 'exited', '2026-12-25T10:00:00.000Z', 'h_old', 'closed')
            """);
        Assert.Equal(1, Version(file));

        using var store = SqliteSessionStore.Open(paths);
        Assert.Equal(StorageSchema.CurrentVersion, Version(store.DatabaseFile));
        var row = store.Find("s_old")!;
        Assert.Equal(("Старая", "h_old", SessionState.Exited, SessionEndReason.Closed, (SessionSource?)null), (row.Title, row.HarnessSessionId, row.State, row.EndReason, row.Source));

        // повторное открытие — шаги уже применены, ничего не ломается
        store.Dispose();
        using var again = SqliteSessionStore.Open(paths);
        Assert.Equal(StorageSchema.CurrentVersion, Version(again.DatabaseFile));
        Assert.Single(again.List());
    }

    [Fact]
    public void Source_ИмпортированнаяСтрокаКругом_ЖиваяБезПометки()
    {
        using var store = SqliteSessionStore.Open(new FakePathProvider(_root));
        store.Save(Record("s_imp", SessionState.Exited) with { Source = SessionSource.Imported, EndReason = null, LastEventAt = null });
        store.Save(Record("s_live"));

        var imported = store.Find("s_imp")!;
        Assert.Equal((SessionSource.Imported, SessionState.Exited, (SessionEndReason?)null), (imported.Source, imported.State, imported.EndReason));
        Assert.Null(store.Find("s_live")!.Source);
        // последняя сверху по COALESCE(last_event_at, created_at): здесь равны — добивает по id
        Assert.Equal(new[] { "s_imp", "s_live" }, store.List().Select(r => r.Id).ToArray());
    }
}
