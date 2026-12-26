using Rharness.Protocol;
using Rharness.Supervisor.Storage;
using TaskStatus = Rharness.Protocol.TaskStatus;

namespace Rharness.Supervisor.Sessions;

/// <summary><c>TaskCreate</c>, ждущий своего результата: id задачи харнес сообщает только в тексте <c>tool_result</c>.</summary>
internal sealed record PendingTaskCreate(string Content, string? ActiveForm);

/// <summary>
/// Задачи одной сессии для стикера «Задачи» (features 3.4): насос применяет к трекеру каждое событие сессии,
/// <see cref="Apply"/> возвращает true, когда список изменился (тогда его пишут в хранилище и шлют
/// <c>session/tasksChanged</c>). Источник — <see cref="TaskSource.Todo"/> (<c>TodoWrite</c>: список приходит целиком)
/// или <see cref="TaskSource.Task"/> (Task*: создание по результату, статус по <c>TaskUpdate</c>); пока харнес
/// ни разу не звал инструменты задач — null, список пуст. Потокобезопасен: пишут насос и старт (наследование
/// при resume), читает <c>session/tasks</c>.
/// </summary>
public sealed class SessionTaskTracker
{
    private readonly object _gate = new();
    private readonly List<SessionTask> _tasks = [];
    private readonly Dictionary<string, PendingTaskCreate> _creates = new(StringComparer.Ordinal);

    // вызовы TaskList, ждущие результата: только их вывод пробуем разобрать как JSON (Read выдаёт JSON-файлы — не трогаем)
    private readonly HashSet<string> _lists = new(StringComparer.Ordinal);

    public SessionTasksState State
    {
        get
        {
            lock (_gate)
            {
                return new SessionTasksState(_tasks.ToArray(), Source, UpdatedAt);
            }
        }
    }

    public TaskSource? Source { get; private set; }

    public DateTime? UpdatedAt { get; private set; }

    /// <summary>Событие сессии → задачи; true — список или источник изменились.</summary>
    public bool Apply(SessionEvent evt)
    {
        lock (_gate)
        {
            return evt switch
            {
                ToolStartEvent { Name: SessionTaskTools.TodoWrite } start => ApplyTodoWrite(start),
                ToolStartEvent { Name: SessionTaskTools.TaskCreate } start => ApplyTaskCreate(start),
                ToolStartEvent { Name: SessionTaskTools.TaskUpdate } start => ApplyTaskUpdate(start),
                ToolStartEvent { Name: SessionTaskTools.TaskList } start => RememberList(start),
                ToolEndEvent end => ApplyToolEnd(end),
                _ => false,
            };
        }
    }

    /// <summary>Продолжение сессии (<c>resumeSessionId</c>): стикер открывается с задачами родителя — у харнеса
    /// при <c>--resume</c> те же id задач, так что <c>TaskUpdate</c> найдёт их в списке.</summary>
    public void Inherit(SessionTasksState parent)
    {
        lock (_gate)
        {
            _tasks.Clear();
            _tasks.AddRange(parent.Tasks);
            Source = parent.Source;
            UpdatedAt = parent.UpdatedAt;
        }
    }

    /// <summary><c>TodoWrite</c> заменяет список целиком; битые аргументы игнорируются.</summary>
    private bool ApplyTodoWrite(ToolStartEvent start)
    {
        if (SessionTaskTools.ParseTodos(start.Input, start.At) is not { Count: > 0 } todos)
        {
            return false;
        }

        _tasks.Clear();
        _tasks.AddRange(todos);
        return Changed(TaskSource.Todo, start.At);
    }

    /// <summary><c>TaskCreate</c>: текст запоминается, задача появится с id из результата.</summary>
    private bool ApplyTaskCreate(ToolStartEvent start)
    {
        if (SessionTaskTools.ParseCreate(start.Input) is { } create)
        {
            _creates[start.ToolCallId] = new PendingTaskCreate(create.Content, create.ActiveForm);
        }

        return false;
    }

    /// <summary><c>TaskUpdate</c>: статус (включая <c>deleted</c>), текст, подсказка; незнакомый id — пропускаем.</summary>
    private bool ApplyTaskUpdate(ToolStartEvent start)
    {
        if (SessionTaskTools.ParseTaskId(start.Input) is not { } id || IndexOf(id) is not { } index)
        {
            return false;
        }

        var (status, subject, activeForm) = SessionTaskTools.ParseUpdate(start.Input);
        if (status == "deleted")
        {
            _tasks.RemoveAt(index);
            return Changed(TaskSource.Task, start.At);
        }

        var current = _tasks[index];
        var parsed = SessionTaskTools.ParseStatus(status);
        _tasks[index] = current with
        {
            Status = parsed ?? current.Status,
            Content = subject ?? current.Content,
            ActiveForm = activeForm ?? current.ActiveForm,
            UpdatedAt = start.At,
        };
        return Changed(TaskSource.Task, start.At);
    }

    private bool RememberList(ToolStartEvent start)
    {
        _lists.Add(start.ToolCallId);
        return false;
    }

    /// <summary>Результат <c>TaskCreate</c> — id задачи; результат <c>TaskList</c> — снимок, если это JSON.</summary>
    private bool ApplyToolEnd(ToolEndEvent end)
    {
        if (_creates.Remove(end.ToolCallId, out var create))
        {
            if (end.IsError)
            {
                return false;
            }

            var id = SessionTaskTools.CreatedTaskId(end.Output) ?? "c" + end.ToolCallId;
            _tasks.Add(new SessionTask(id, create.Content, TaskStatus.Pending, end.At, create.ActiveForm));
            return Changed(TaskSource.Task, end.At);
        }

        if (!_lists.Remove(end.ToolCallId) || end.IsError || SessionTaskTools.ParseTaskList(end.Output, end.At) is not { Count: > 0 } listed)
        {
            return false;
        }

        foreach (var task in listed)
        {
            var index = IndexOf(task.Id);
            if (index is { } i)
            {
                _tasks[i] = task;
            }
            else
            {
                _tasks.Add(task);
            }
        }

        return Changed(TaskSource.Task, end.At);
    }

    private int? IndexOf(string id)
    {
        for (var i = 0; i < _tasks.Count; i++)
        {
            if (string.Equals(_tasks[i].Id, id, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return null;
    }

    private bool Changed(TaskSource source, DateTime at)
    {
        Source = source;
        UpdatedAt = at;
        return true;
    }
}
