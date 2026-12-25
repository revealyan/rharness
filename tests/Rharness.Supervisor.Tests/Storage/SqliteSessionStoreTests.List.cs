using Rharness.Protocol;
using Rharness.Supervisor.Storage;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Storage;

/// <summary>Список (последние сверху), rename, убитое супервизором становится exited; перезапуск с той же базой.</summary>
public partial class SqliteSessionStoreTests
{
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
}
