using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Tests.Sessions;
using TaskStatus = Rharness.Protocol.TaskStatus;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// R0.6 через роутер на фейках: <c>session/tasks</c> и уведомление <c>session/tasksChanged</c> по событиям TodoWrite / Task*;
/// <c>session/commands</c> — по capabilities адаптера, <c>commands</c> в результате <c>session/start</c>; <c>session/command</c> —
/// interrupt как <c>session/interrupt</c>, slash-команда уходит адаптеру сообщением, прочее — ошибки раздела 6.
/// </summary>
public class WidgetsMethodsTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private const string Start = """{"harness":"claude","projectPath":"C:\\work\\app","accountId":"claude:oauth","prompt":"задачи"}""";

    [Fact]
    public async Task Задачи_TodoWrite_УведомлениеИСписок_ИзвестныйСписок_TaskCreatePending()
    {
        var setup = new ResourcesTestSetup();
        setup.InstallClaude();
        var router = await setup.InitializedRouterAsync();
        var (adapter, sessionId) = await StartAsync(setup, router, capabilities: new(Interrupt: true, SlashCommands: true));

        adapter.Emit(new ToolStartEvent(sessionId, 0, default, "w1", "TodoWrite", HostTest.Element("""{"todos":[{"content":"alpha","status":"in_progress","activeForm":"Делаю alpha"},{"content":"beta","status":"pending"}]}""")));
        await setup.Sessions.WaitUntilAsync(() => Notifications(setup).Count >= 1, Ct);
        Assert.Equal(new SessionTasksChangedNotification(sessionId), Notifications(setup)[0]);
        var tasks = (await router.CallAsync(4, Methods.SessionTasks, $$"""{"sessionId":"{{sessionId}}"}"""))!.Result(ProtocolJson.Wire.SessionTasksResult);
        Assert.Equal((TaskSource.Todo, 2), (tasks.Source, tasks.Tasks.Length));
        Assert.Equal(("1", "alpha", TaskStatus.InProgress, "Делаю alpha"), (tasks.Tasks[0].Id, tasks.Tasks[0].Content, tasks.Tasks[0].Status, tasks.Tasks[0].ActiveForm));

        // TaskCreate без статусов → pending, id из результата
        adapter.Emit(new ToolStartEvent(sessionId, 0, default, "c1", "TaskCreate", HostTest.Element("""{"subject":"gamma","description":"новая"}""")));
        adapter.Emit(new ToolEndEvent(sessionId, 0, default, "c1", "Task #7 created successfully: gamma", false, 3));
        await setup.Sessions.WaitUntilAsync(() => Notifications(setup).Count >= 2, Ct);
        tasks = (await router.CallAsync(5, Methods.SessionTasks, $$"""{"sessionId":"{{sessionId}}"}"""))!.Result(ProtocolJson.Wire.SessionTasksResult);
        Assert.Equal(TaskSource.Task, tasks.Source);
        Assert.Equal(("7", "gamma", TaskStatus.Pending), (tasks.Tasks[^1].Id, tasks.Tasks[^1].Content, tasks.Tasks[^1].Status));
        Assert.NotNull(tasks.UpdatedAt);

        // ошибки: незнакомая сессия, нет поля
        var unknown = await router.CallAsync(6, Methods.SessionTasks, """{"sessionId":"s_nope"}""");
        Assert.Equal((int)RpcErrorCode.SessionNotFound, unknown!.Error!.Code);
        Assert.Equal((int)RpcErrorCode.InvalidParams, (await router.CallAsync(7, Methods.SessionTasks))!.Error!.Code);
        await setup.Sessions.Manager.DisposeAsync();
    }

    [Fact]
    public async Task Команды_ПоВозможностям_InterruptВАдаптер_SlashСообщением_Ошибки()
    {
        var setup = new ResourcesTestSetup();
        setup.InstallClaude();
        var router = await setup.InitializedRouterAsync();
        var (adapter, sessionId) = await StartAsync(setup, router, capabilities: new(Interrupt: true, SlashCommands: true));

        var commands = (await router.CallAsync(4, Methods.SessionCommands, $$"""{"sessionId":"{{sessionId}}"}"""))!.Result(ProtocolJson.Wire.SessionCommandsResult).Commands;
        Assert.Equal(new[] { "interrupt", "compact", "context", "cost", "model", "rename" }, commands.Select(c => c.Id).ToArray());
        Assert.Equal((SessionCommandKind.Slash, "instructions"), (commands[1].Kind, commands[1].Args));

        Assert.Null((await router.CallAsync(5, Methods.SessionCommand, $$"""{"sessionId":"{{sessionId}}","command":"interrupt"}"""))!.Error);
        Assert.Equal(1, adapter.Interruptions);

        // slash-команда — ход: пока идёт первый ход (сессия стартовала с промптом) — SESSION_BUSY, после turnEnd — уходит сообщением
        var busy = await router.CallAsync(6, Methods.SessionCommand, $$"""{"sessionId":"{{sessionId}}","command":"cost"}""");
        Assert.Equal((int)RpcErrorCode.SessionBusy, busy!.Error!.Code);
        adapter.Emit(new TurnEndEvent(sessionId, 0, default, 5, StopReason.EndTurn));
        await setup.Sessions.WaitUntilAsync(() => !setup.Sessions.Manager.List().First(s => s.SessionId == sessionId).TurnActive, Ct);
        Assert.Null((await router.CallAsync(7, Methods.SessionCommand, $$"""{"sessionId":"{{sessionId}}","command":"cost"}"""))!.Error);
        adapter.Emit(new TurnEndEvent(sessionId, 0, default, 5, StopReason.EndTurn));
        await setup.Sessions.WaitUntilAsync(() => !setup.Sessions.Manager.List().First(s => s.SessionId == sessionId).TurnActive, Ct);
        Assert.Null((await router.CallAsync(8, Methods.SessionCommand, $$"""{"sessionId":"{{sessionId}}","command":"model","args":"sonnet"}"""))!.Error);
        Assert.Equal(new[] { "/cost", "/model sonnet" }, adapter.Messages);

        var unknown = await router.CallAsync(9, Methods.SessionCommand, $$"""{"sessionId":"{{sessionId}}","command":"clear"}""");
        Assert.Equal((int)RpcErrorCode.InvalidParams, unknown!.Error!.Code);
        Assert.Contains("\"field\":\"command\"", unknown.Error.Data!.Value.GetRawText());
        var rename = await router.CallAsync(10, Methods.SessionCommand, $$"""{"sessionId":"{{sessionId}}","command":"rename"}""");
        Assert.Equal((int)RpcErrorCode.NotSupported, rename!.Error!.Code);
        Assert.Contains("command:rename", rename.Error.Data!.Value.GetRawText());
        Assert.Equal((int)RpcErrorCode.InvalidParams, (await router.CallAsync(11, Methods.SessionCommand, $$"""{"sessionId":"{{sessionId}}","command":"cost","args":"{{new string('x', 2001)}}"}"""))!.Error!.Code);
        Assert.Equal((int)RpcErrorCode.SessionNotFound, (await router.CallAsync(12, Methods.SessionCommand, """{"sessionId":"s_nope","command":"cost"}"""))!.Error!.Code);
        await setup.Sessions.Manager.DisposeAsync();
    }

    [Fact]
    public async Task Команды_БезSlashИResume_ТолькоМетоды_SlashNotSupported()
    {
        var setup = new ResourcesTestSetup();
        setup.InstallClaude();
        var router = await setup.InitializedRouterAsync();
        var (_, sessionId) = await StartAsync(setup, router, capabilities: new(Resume: true));

        var commands = (await router.CallAsync(4, Methods.SessionCommands, $$"""{"sessionId":"{{sessionId}}"}"""))!.Result(ProtocolJson.Wire.SessionCommandsResult).Commands;
        Assert.Equal(new[] { "rename", "resume" }, commands.Select(c => c.Id).ToArray());
        var slash = await router.CallAsync(5, Methods.SessionCommand, $$"""{"sessionId":"{{sessionId}}","command":"cost"}""");
        Assert.Equal((int)RpcErrorCode.NotSupported, slash!.Error!.Code);
        Assert.Contains("\"feature\":\"slashCommands\"", slash.Error.Data!.Value.GetRawText());
        var interrupt = await router.CallAsync(6, Methods.SessionCommand, $$"""{"sessionId":"{{sessionId}}","command":"interrupt"}""");
        Assert.Equal((int)RpcErrorCode.NotSupported, interrupt!.Error!.Code); // interrupt без cap — как session/interrupt
        await setup.Sessions.Manager.DisposeAsync();
    }

    private static async Task<(FakeHarnessAdapter Adapter, string SessionId)> StartAsync(ResourcesTestSetup setup, MethodRouter router, Capabilities capabilities)
    {
        // подменяем возможности адаптера, который создаст фабрика setup.Sessions
        var created = setup.Sessions.Created.Reader.ReadAsync(Ct);
        var starting = router.CallAsync(3, Methods.SessionStart, Start);
        var adapter = await created;
        adapter.Capabilities = capabilities;
        adapter.Initialize();
        var start = (await starting)!.Result(ProtocolJson.Wire.SessionStartResult);
        Assert.Equal(SessionCommands.Ids(capabilities), start.Commands);
        return (adapter, start.SessionId);
    }

    private static List<SessionTasksChangedNotification> Notifications(ResourcesTestSetup setup) =>
        setup.Sessions.Frames().Where(f => f.Method == Methods.SessionTasksChanged)
            .Select(f => f.Params!.Value.Deserialize(ProtocolJson.Wire.SessionTasksChangedNotification)!)
            .ToList();
}
