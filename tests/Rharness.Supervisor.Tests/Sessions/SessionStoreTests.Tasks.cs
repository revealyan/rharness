using Rharness.Protocol;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Tests.Host;
using TaskStatus = Rharness.Protocol.TaskStatus;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>
/// Задачи стикера на настоящем SQLite (features 3.4, миграция 12): насос пишет список в <c>session_tasks</c> при каждом изменении,
/// закрытая сессия открывается со стикером из базы (перезапуск менеджера — та же база), продолжение наследует задачи родителя
/// и пишёт их в свою строку сразу после init.
/// </summary>
public partial class SessionStoreTests
{
    [Fact]
    public async Task Задачи_ПишутсяНасосом_ЗакрытаяЧитаетсяИзБазы_ПерезапускМенеджера()
    {
        string id;
        using (var test = Open())
        {
            await using var manager = test.Setup.Manager;
            var (adapter, result) = await test.Setup.StartAsync(prompt: "с задачами", ct: Ct);
            id = result.SessionId;
            adapter.Emit(new ToolStartEvent(id, 0, default, "w1", "TodoWrite", HostTest.Element("""{"todos":[{"content":"alpha","status":"completed"},{"content":"beta","status":"in_progress","activeForm":"Делаю beta"}]}""")));
            await test.Setup.WaitUntilAsync(() => test.Store.LoadTasks(id).Tasks.Count == 2, Ct);

            var live = await manager.TasksAsync(new(id), Ct);
            Assert.Equal(("beta", TaskStatus.InProgress, TaskSource.Todo), (live.Tasks[1].Content, live.Tasks[1].Status, live.Source));
            await manager.CloseAsync(new(id), Ct);
        }

        using var again = Open(); // новый менеджер, та же база
        await using (again.Setup.Manager)
        {
            var closed = await again.Setup.Manager.TasksAsync(new(id), Ct);
            Assert.Equal(new[] { ("1", "alpha", TaskStatus.Completed), ("2", "beta", TaskStatus.InProgress) }, closed.Tasks.Select(t => (t.Id, t.Content, t.Status)).ToArray());
            Assert.Equal(("Делаю beta", TaskSource.Todo), (closed.Tasks[1].ActiveForm, closed.Source));
            Assert.NotNull(closed.UpdatedAt);
        }
    }

    [Fact]
    public async Task Продолжение_НаследуетЗадачиРодителя_ПишетВСвоюСтроку()
    {
        string parentId;
        using (var parent = Open())
        {
            await using var manager = parent.Setup.Manager;
            var (adapter, result) = await parent.Setup.StartAsync(prompt: "родитель", ct: Ct);
            parentId = result.SessionId;
            adapter.Emit(new ToolStartEvent(parentId, 0, default, "w1", "TodoWrite", HostTest.Element("""{"todos":[{"content":"alpha","status":"pending"}]}""")));
            await parent.Setup.WaitUntilAsync(() => parent.Store.LoadTasks(parentId).Tasks.Count == 1, Ct);
            await manager.CloseAsync(new(parentId), Ct);
        }

        using var test = Open();
        await using var childManager = test.Setup.Manager;
        var start = childManager.StartAsync(test.Setup.StartParams(prompt: "продолжай") with { ResumeSessionId = parentId }, Ct);
        var child = await test.Setup.Created.Reader.ReadAsync(Ct);
        child.Initialize();
        var resumed = await start;

        Assert.Equal(parentId, childManager.List().First(s => s.SessionId == resumed.SessionId).ParentId);
        var inherited = test.Store.LoadTasks(resumed.SessionId);
        Assert.Equal(("alpha", TaskSource.Todo), (Assert.Single(inherited.Tasks).Content, inherited.Source));
        var live = await childManager.TasksAsync(new(resumed.SessionId), Ct);
        Assert.Equal("alpha", Assert.Single(live.Tasks).Content);

        // родитель остался при своём списке
        Assert.Single(test.Store.LoadTasks(parentId).Tasks);
    }
}
