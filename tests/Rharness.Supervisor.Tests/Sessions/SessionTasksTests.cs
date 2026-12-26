using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Tests.Host;
using TaskStatus = Rharness.Protocol.TaskStatus;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>
/// Трекер задач стикера на событиях живых прогонов 2.1.229: <c>TodoWrite</c> заменяет список целиком (id — номер строки),
/// Task*: <c>TaskCreate</c> ждёт результата с «Task #N created», <c>TaskUpdate</c> меняет статус/текст/удаляет,
/// <c>TaskList</c> с JSON-результатом — снимок; прочие события список не трогают.
/// </summary>
public class SessionTasksTests
{
    private static readonly DateTime At = new(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void TodoWrite_ВесьСписокЦеликом_IdНомерСтроки_ИсточникTodo()
    {
        var tracker = new SessionTaskTracker();
        Assert.Null(tracker.State.Source);

        var changed = tracker.Apply(Start("TodoWrite", """{"todos":[{"content":"alpha","status":"in_progress","activeForm":"Делаю alpha"},{"content":"beta","status":"pending","activeForm":"beta"},{"content":"gamma","status":"completed"}]}"""));

        Assert.True(changed);
        var state = tracker.State;
        Assert.Equal(TaskSource.Todo, state.Source);
        Assert.Equal(At, state.UpdatedAt);
        Assert.Equal(new[] { ("1", "alpha", TaskStatus.InProgress, "Делаю alpha"), ("2", "beta", TaskStatus.Pending, "beta"), ("3", "gamma", TaskStatus.Completed, (string?)null) },
            state.Tasks.Select(t => (t.Id, t.Content, t.Status, t.ActiveForm)).ToArray());

        // повторный вызов — новое состояние списка, а не добавление
        Assert.True(tracker.Apply(Start("TodoWrite", """{"todos":[{"content":"alpha","status":"completed"},{"content":"delta","status":"in_progress"}]}""", at: At.AddSeconds(5))));
        Assert.Equal(new[] { ("1", TaskStatus.Completed), ("2", TaskStatus.InProgress) }, tracker.State.Tasks.Select(t => (t.Id, t.Status)).ToArray());
        Assert.Equal(At.AddSeconds(5), tracker.State.UpdatedAt);
    }

    [Fact]
    public void TodoWrite_БитыйАргумент_НичегоНеМеняется()
    {
        var tracker = new SessionTaskTracker();
        Assert.False(tracker.Apply(Start("TodoWrite", """{"todos":"нет"}""")));
        Assert.False(tracker.Apply(Start("TodoWrite", """{"todos":[]}""")));
        Assert.False(tracker.Apply(Start("TodoWrite", """{"file_path":"x"}""")));
        Assert.Null(tracker.State.Source);
        Assert.Empty(tracker.State.Tasks);
    }

    [Fact]
    public void TaskCreate_ЗадачаПоявляетсяСIdИзРезультата_ПотомСтатусыTaskUpdate()
    {
        var tracker = new SessionTaskTracker();
        Assert.False(tracker.Apply(Start("TaskCreate", """{"subject":"alpha","description":"Задача alpha"}""", toolCallId: "c1")));
        Assert.Empty(tracker.State.Tasks); // id известен только из tool_result

        Assert.True(tracker.Apply(End("c1", "Task #1 created successfully: alpha", At.AddSeconds(1))));
        Assert.False(tracker.Apply(Start("TaskCreate", """{"subject":"beta"}""", toolCallId: "c2", at: At.AddSeconds(2)))); // до результата — не изменилось
        Assert.True(tracker.Apply(End("c2", "Task #2 created successfully: beta", At.AddSeconds(3))));
        Assert.Equal(TaskSource.Task, tracker.State.Source);
        Assert.Equal(new[] { ("1", "alpha", TaskStatus.Pending), ("2", "beta", TaskStatus.Pending) }, tracker.State.Tasks.Select(t => (t.Id, t.Content, t.Status)).ToArray());

        Assert.True(tracker.Apply(Start("TaskUpdate", """{"taskId":"1","status":"in_progress"}""", toolCallId: "u1", at: At.AddSeconds(4))));
        Assert.True(tracker.Apply(Start("TaskUpdate", """{"taskId":2,"status":"completed","subject":"beta (готово)"}""", toolCallId: "u2", at: At.AddSeconds(5)))); // числовой taskId тоже читаем
        Assert.Equal(new[] { ("1", "alpha", TaskStatus.InProgress), ("2", "beta (готово)", TaskStatus.Completed) }, tracker.State.Tasks.Select(t => (t.Id, t.Content, t.Status)).ToArray());
        Assert.Equal(At.AddSeconds(4), tracker.State.Tasks[0].UpdatedAt);

        Assert.True(tracker.Apply(Start("TaskUpdate", """{"taskId":"1","status":"deleted"}""", toolCallId: "u3", at: At.AddSeconds(6))));
        Assert.Equal(["2"], tracker.State.Tasks.Select(t => t.Id).ToArray());
    }

    [Fact]
    public void TaskCreate_ОшибкаРезультата_ЗадачаНеДобавляется_НезнакомыйTaskUpdateПропускается()
    {
        var tracker = new SessionTaskTracker();
        tracker.Apply(Start("TaskCreate", """{"subject":"alpha"}""", toolCallId: "c1"));
        Assert.False(tracker.Apply(End("c1", "Task tool error", At.AddSeconds(1), isError: true)));
        Assert.Empty(tracker.State.Tasks);

        Assert.False(tracker.Apply(Start("TaskUpdate", """{"taskId":"7","status":"completed"}""", toolCallId: "u1")));
        Assert.False(tracker.Apply(Start("TaskUpdate", """{"status":"completed"}""", toolCallId: "u2")));
        Assert.Null(tracker.State.Source);

        // без «Task #N» в тексте — задача всё равно появляется, id от toolCallId
        tracker.Apply(Start("TaskCreate", """{"subject":"gamma"}""", toolCallId: "c9"));
        Assert.True(tracker.Apply(End("c9", "Created", At.AddSeconds(2))));
        var task = tracker.State.Tasks[0];
        Assert.Equal(("c" + "c9", "gamma", TaskStatus.Pending, At.AddSeconds(2)), (task.Id, task.Content, task.Status, task.UpdatedAt)); // синтетический id: «c» + toolCallId
    }

    [Fact]
    public void TaskList_JsonРезультат_СнимокДополняетИОбновляет()
    {
        var tracker = new SessionTaskTracker();
        tracker.Apply(Start("TaskCreate", """{"subject":"alpha"}""", toolCallId: "c1"));
        tracker.Apply(End("c1", "Task #1 created successfully: alpha", At.AddSeconds(1)));

        tracker.Apply(Start("TaskList", "{}", toolCallId: "l1", at: At.AddSeconds(2)));
        Assert.True(tracker.Apply(End("l1", """{"tasks":[{"id":"1","subject":"alpha","status":"completed"},{"id":"2","subject":"beta","status":"pending","activeForm":"beta"}]}""", At.AddSeconds(3))));
        Assert.Equal(new[] { ("1", TaskStatus.Completed), ("2", TaskStatus.Pending) }, tracker.State.Tasks.Select(t => (t.Id, t.Status)).ToArray());
        Assert.Equal("beta", tracker.State.Tasks[1].ActiveForm);

        // человекочитаемый текст (таблица) не разбирается; Read с JSON-выводом вне TaskList — тоже не трогается
        tracker.Apply(Start("TaskList", "{}", toolCallId: "l2"));
        Assert.False(tracker.Apply(End("l2", "#1 completed: alpha\n#2 pending: beta", At.AddSeconds(4))));
        Assert.False(tracker.Apply(End("r1", """{"tasks":[]}""", At.AddSeconds(5))));
        Assert.Equal(At.AddSeconds(3), tracker.State.UpdatedAt);
    }

    [Fact]
    public void ПрочиеСобытия_ЗадачНеКасаются()
    {
        var tracker = new SessionTaskTracker();
        Assert.False(tracker.Apply(new TextDeltaEvent("s_1", 1, At, "текст")));
        Assert.False(tracker.Apply(Start("Bash", """{"command":"ls"}""", toolCallId: "b1")));
        Assert.False(tracker.Apply(End("b1", "ok", At)));
        Assert.Null(tracker.State.Source);
    }

    [Fact]
    public void Inherit_ЗадачиРодителя_СТемЖеИсточником()
    {
        var parent = new SessionTaskTracker();
        parent.Apply(Start("TodoWrite", """{"todos":[{"content":"alpha","status":"completed"},{"content":"beta","status":"in_progress"}]}"""));
        var child = new SessionTaskTracker();
        child.Inherit(parent.State);
        Assert.Equal(TaskSource.Todo, child.State.Source);
        Assert.Equal(["1", "2"], child.State.Tasks.Select(t => t.Id).ToArray());
        Assert.True(child.Apply(Start("TodoWrite", """{"todos":[{"content":"beta","status":"completed"}]}""", at: At.AddSeconds(9))));
        Assert.Single(child.State.Tasks);
    }

    private static ToolStartEvent Start(string tool, string input, string toolCallId = "t1", DateTime? at = null) =>
        new("s_1", 0, at ?? At, toolCallId, tool, HostTest.Element(input));

    private static ToolEndEvent End(string toolCallId, string output, DateTime at, bool isError = false) =>
        new("s_1", 0, at, toolCallId, output, isError, 1);
}
