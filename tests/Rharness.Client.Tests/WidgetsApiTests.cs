using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Rharness.Protocol;
using TaskStatus = Rharness.Protocol.TaskStatus;

namespace Rharness.Client.Tests;

/// <summary>
/// R0.6: <c>TasksApi</c> (<c>session/tasks</c>), <c>SessionsApi.CommandsAsync/CommandAsync</c>, <c>ProcessesApi</c>
/// (<c>process/list</c>, <c>ports/list</c>, <c>process/watch|unwatch</c>) — параметры на проводе и разбор результатов;
/// уведомления <c>session/tasksChanged</c> и <c>process/snapshot</c> поднимаются типизированными событиями.
/// </summary>
public class WidgetsApiTests
{
    private const string Tasks =
        """{"tasks":[{"id":"1","content":"alpha","status":"inProgress","updatedAt":"2026-12-26T10:00:00.000Z","activeForm":"Делаю alpha"}],"updatedAt":"2026-12-26T10:00:00.000Z","source":"task"}""";

    private const string Commands =
        """{"commands":[{"id":"interrupt","title":"Прервать","kind":"method"},{"id":"cost","title":"Стоимость","kind":"slash"}]}""";

    private const string Snapshot =
        """{"sessionId":"s_1","at":"2026-12-26T10:00:00.000Z","processes":[{"pid":4242,"parentPid":1000,"name":"node.exe","sessionId":"s_1","workingSetMb":182.3}],"ports":[{"protocol":"tcp","address":"0.0.0.0","port":3000,"pid":4242,"sessionId":"s_1","name":"node.exe"}]}""";

    [Fact]
    public async Task Задачи_ПараметрыИРезультат_УведомлениеСобытием()
    {
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.SessionTasks, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(Tasks))));
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);
        var changed = new TaskCompletionSource<SessionTasksChangedNotification>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.TasksChanged += n => changed.TrySetResult(n);

        var tasks = await client.Tasks.TasksAsync("s_1", ClientTest.Ct);
        Assert.Equal((TaskStatus.InProgress, TaskSource.Task, "Делаю alpha"), (tasks.Tasks[0].Status, tasks.Source, tasks.Tasks[0].ActiveForm));
        Assert.True(ClientTest.SameJson(ClientTest.Element("""{"sessionId":"s_1"}"""), ClientTest.Params(supervisor.Request(Methods.SessionTasks))));

        supervisor.Notify(Methods.SessionTasksChanged, """{"sessionId":"s_1"}""");
        Assert.Equal("s_1", (await changed.Task.WaitAsync(ClientTest.Timeout, ClientTest.Ct)).SessionId);
    }

    [Fact]
    public async Task Команды_СписокИЗапуск_Аргументы()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.SessionCommands, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(Commands)));
            s.On(Methods.SessionCommand, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
        });
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var commands = await client.Sessions.CommandsAsync("s_1", ClientTest.Ct);
        Assert.Equal(new[] { (SessionCommandKind.Method, "interrupt"), (SessionCommandKind.Slash, "cost") }, commands.Commands.Select(c => (c.Kind, c.Id)).ToArray());

        await client.Sessions.CommandAsync("s_1", "cost", ct: ClientTest.Ct);
        await client.Sessions.CommandAsync("s_1", "model", "sonnet", ClientTest.Ct);
        var sent = supervisor.Requests.Where(r => r.Method == Methods.SessionCommand).ToList();
        Assert.True(ClientTest.SameJson(ClientTest.Element("""{"sessionId":"s_1","command":"cost"}"""), ClientTest.Params(sent[0]))); // args без значения не пишется
        Assert.Equal(("model", "sonnet"), (Params(sent[1], ProtocolJson.Wire.SessionCommandParams).Command, Params(sent[1], ProtocolJson.Wire.SessionCommandParams).Args));
    }

    [Fact]
    public async Task Процессы_СписокПортыПодписка_СнимокСобытием()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.ProcessList, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element("""{"processes":[]}""")));
            s.On(Methods.PortsList, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element("""{"ports":[]}""")));
            s.On(Methods.ProcessWatch, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
            s.On(Methods.ProcessUnwatch, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
        });
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);
        var snapshot = new TaskCompletionSource<ProcessSnapshotNotification>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.ProcessSnapshot += n => snapshot.TrySetResult(n);

        Assert.Empty((await client.Processes.ListAsync(ct: ClientTest.Ct)).Processes);
        Assert.Empty((await client.Processes.PortsAsync("s_1", ClientTest.Ct)).Ports);
        await client.Processes.WatchAsync("s_1", 5000, ClientTest.Ct);
        await client.Processes.WatchAsync("s_2", ct: ClientTest.Ct);
        await client.Processes.UnwatchAsync("s_1", ClientTest.Ct);

        Assert.True(ClientTest.SameJson(ClientTest.Element("""{}"""), ClientTest.Params(supervisor.Request(Methods.ProcessList))));
        Assert.True(ClientTest.SameJson(ClientTest.Element("""{"sessionId":"s_1"}"""), ClientTest.Params(supervisor.Request(Methods.PortsList))));
        Assert.Equal((5000, (int?)null), (
            Params(supervisor.Request(Methods.ProcessWatch), ProtocolJson.Wire.ProcessWatchParams).IntervalMs,
            Params(supervisor.Requests.Where(r => r.Method == Methods.ProcessWatch).Last(), ProtocolJson.Wire.ProcessWatchParams).IntervalMs));
        Assert.Equal("s_1", Params(supervisor.Request(Methods.ProcessUnwatch), ProtocolJson.Wire.ProcessUnwatchParams).SessionId);

        supervisor.Notify(Methods.ProcessSnapshot, Snapshot);
        var received = await snapshot.Task.WaitAsync(ClientTest.Timeout, ClientTest.Ct);
        Assert.Equal((4242, 1000, 182.3, PortProtocol.Tcp, 3000, "node.exe"), (received.Processes[0].Pid, received.Processes[0].ParentPid, received.Processes[0].WorkingSetMb, received.Ports[0].Protocol, received.Ports[0].Port, received.Ports[0].Name));
    }

    private static T Params<T>(RpcMessage request, JsonTypeInfo<T> typeInfo) =>
        JsonSerializer.Deserialize(ClientTest.Params(request), typeInfo)!;
}
