using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>
/// R0.6: задачи стикера (<c>session/tasks</c>, <c>session/tasksChanged</c>), меню команд (<c>session/commands</c>,
/// <c>session/command</c>, <c>commands</c> в <c>session/start</c>), процессы и порты (<c>process/*</c>, <c>ports/list</c>),
/// событие <c>compactBoundary</c> в union по kind. Форматы — дословно из docs/protocol.md, раздел 11.
/// </summary>
public class WidgetsDtoTests
{
    [Fact]
    public void Задачи_Roundtrip_СтатусыИИсточникCamelCase()
    {
        const string json =
            """{"tasks":[{"id":"1","content":"alpha","status":"inProgress","updatedAt":"2026-12-26T10:00:00.000Z","activeForm":"Делаю alpha"},{"id":"2","content":"beta","status":"pending","updatedAt":"2026-12-26T10:00:01.000Z"}],"updatedAt":"2026-12-26T10:00:01.000Z","source":"task"}""";

        Json.RoundtripIsEquivalent(json, ProtocolJson.Wire.SessionTasksResult);
        var result = JsonSerializer.Deserialize(json, ProtocolJson.Wire.SessionTasksResult)!;
        Assert.Equal((TaskStatus.InProgress, TaskSource.Task, 2), (result.Tasks[0].Status, result.Source!.Value, result.Tasks.Length));
        Assert.Equal(("Делаю alpha", (string?)null), (result.Tasks[0].ActiveForm, result.Tasks[1].ActiveForm));

        var empty = JsonSerializer.Deserialize("""{"tasks":[]}""", ProtocolJson.Wire.SessionTasksResult)!;
        Assert.Empty(empty.Tasks);
        Assert.Null(empty.Source);
        Assert.Null(empty.UpdatedAt);
    }

    [Fact]
    public void Задачи_УведомлениеОбИзменении_Roundtrip()
    {
        Json.RoundtripIsEquivalent("""{"sessionId":"s_1"}""", ProtocolJson.Wire.SessionTasksChangedNotification);
        Assert.Equal(("session/tasks", "session/tasksChanged"), (Methods.SessionTasks, Methods.SessionTasksChanged));
    }

    [Fact]
    public void Команды_СписокИЗапуск_Roundtrip()
    {
        const string json =
            """{"commands":[{"id":"interrupt","title":"Прервать","kind":"method"},{"id":"compact","title":"Сжать контекст","kind":"slash","args":"instructions"},{"id":"cost","title":"Стоимость","kind":"slash"}]}""";

        Json.RoundtripIsEquivalent(json, ProtocolJson.Wire.SessionCommandsResult);
        var result = JsonSerializer.Deserialize(json, ProtocolJson.Wire.SessionCommandsResult)!;
        Assert.Equal(new[] { SessionCommandKind.Method, SessionCommandKind.Slash, SessionCommandKind.Slash }, result.Commands.Select(c => c.Kind).ToArray());
        Json.RoundtripIsEquivalent("""{"sessionId":"s_1","command":"model","args":"sonnet"}""", ProtocolJson.Wire.SessionCommandParams);
        Json.RoundtripIsEquivalent("""{"sessionId":"s_1","command":"compact"}""", ProtocolJson.Wire.SessionCommandParams);
    }

    [Fact]
    public void SessionStart_СКомандами_Roundtrip_БезКомандЧитается()
    {
        const string withCommands =
            """{"sessionId":"s_1","model":"m","cwd":"C:\\work\\app","permissionMode":"default","capabilities":["interrupt","slashCommands"],"commands":["interrupt","compact","cost","context","model","rename","resume"]}""";

        Json.RoundtripIsEquivalent(withCommands, ProtocolJson.Wire.SessionStartResult);
        var old = JsonSerializer.Deserialize(
            """{"sessionId":"s_1","model":"m","cwd":"C:\\work\\app","permissionMode":"default","capabilities":["interrupt"]}""",
            ProtocolJson.Wire.SessionStartResult)!;
        Assert.Null(old.Commands);
    }

    [Fact]
    public void Процессы_Снимок_Roundtrip()
    {
        const string json =
            """{"sessionId":"s_1","at":"2026-12-26T10:00:00.000Z","processes":[{"pid":4242,"parentPid":1000,"name":"node.exe","sessionId":"s_1","startTime":"2026-12-26T09:59:00.000Z","workingSetMb":182.3},{"pid":4243,"parentPid":4242,"name":"ping.exe","sessionId":"s_1","startTime":"2026-12-26T09:59:10.000Z","cpuMs":312,"workingSetMb":2.1}],"ports":[{"protocol":"tcp","address":"0.0.0.0","port":3000,"pid":4242,"sessionId":"s_1","name":"node.exe"},{"protocol":"udp","address":"127.0.0.1","port":5353,"pid":4243,"sessionId":"s_1"}]}""";

        Json.RoundtripIsEquivalent(json, ProtocolJson.Wire.ProcessSnapshotNotification);
        var snapshot = JsonSerializer.Deserialize(json, ProtocolJson.Wire.ProcessSnapshotNotification)!;
        Assert.Equal((4242, 1000, "node.exe", (int?)null, 182.3), (snapshot.Processes[0].Pid, snapshot.Processes[0].ParentPid, snapshot.Processes[0].Name, snapshot.Processes[0].CpuMs, snapshot.Processes[0].WorkingSetMb));
        Assert.Equal(PortProtocol.Udp, snapshot.Ports[1].Protocol);

        Json.RoundtripIsEquivalent("""{"sessionId":"s_1","intervalMs":5000}""", ProtocolJson.Wire.ProcessWatchParams);
        Json.RoundtripIsEquivalent("""{"sessionId":"s_1"}""", ProtocolJson.Wire.ProcessWatchParams);
        Json.RoundtripIsEquivalent("""{}""", ProtocolJson.Wire.SessionFilterParams);
        Json.RoundtripIsEquivalent("""{"processes":[]}""", ProtocolJson.Wire.ProcessListResult);
        Json.RoundtripIsEquivalent("""{"ports":[]}""", ProtocolJson.Wire.PortsListResult);
        Assert.Equal(("process/list", "ports/list", "process/watch", "process/unwatch", "process/snapshot"),
            (Methods.ProcessList, Methods.PortsList, Methods.ProcessWatch, Methods.ProcessUnwatch, Methods.ProcessSnapshot));
    }

    [Fact]
    public void CompactBoundary_ВUnionПоВиду()
    {
        const string json =
            """{"kind":"compactBoundary","sessionId":"s_1","seq":7,"at":"2026-12-26T10:00:00.000Z","trigger":"manual","preTokens":27668,"postTokens":4320,"durationMs":28835}""";

        var evt = Assert.IsType<CompactBoundaryEvent>(JsonSerializer.Deserialize(json, ProtocolJson.Wire.SessionEvent));
        Assert.Equal((CompactTrigger.Manual, 27668, 4320, 28835), (evt.Trigger, evt.PreTokens, evt.PostTokens, evt.DurationMs));
        Json.AssertEquivalent(json, JsonSerializer.Serialize(evt, ProtocolJson.Wire.SessionEvent));
        Assert.Equal(Kinds.CompactBoundary, evt.Kind);
    }
}
