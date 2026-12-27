using System.Collections.ObjectModel;
using Rharness.Client;
using Rharness.Protocol;
using TaskStatus = Rharness.Protocol.TaskStatus;

namespace Rharness.Presentation.Session;

/// <summary>Одна задача стикера; <see cref="DisplayText"/> — «что делается сейчас» (<c>activeForm</c>) для идущей, иначе текст.</summary>
public sealed class TaskItemViewModel(SessionTask task) : ViewModelBase
{
    public string Id { get; } = task.Id;

    public string Content { get; } = task.Content;

    public TaskStatus Status { get; } = task.Status;

    public string? ActiveForm { get; } = task.ActiveForm;

    public DateTime UpdatedAt { get; } = task.UpdatedAt;

    public bool IsCompleted => Status == TaskStatus.Completed;

    public bool IsInProgress => Status == TaskStatus.InProgress;

    public bool IsPending => Status == TaskStatus.Pending;

    public string DisplayText => IsInProgress && !string.IsNullOrWhiteSpace(ActiveForm) ? ActiveForm! : Content;
}

/// <summary>
/// Стикер «Задачи» над композером (features 3.4, Perimeter v1): список ведёт харнес (Task*/TodoWrite), супервизор считает
/// (<c>session/tasks</c>, уведомление <c>session/tasksChanged</c>), оболочка рисует: шапка «Задачи 7/19 · ✓ 7», ниже —
/// идущие ◌ и ждущие ○ (завершённые — только счётчиком). Показан, только когда есть задачи. Сворачивается в шапку
/// (<see cref="IsExpanded"/>, не переживает перезапуск). Закрытая сессия открывается со стикером — задачи из хранилища.
/// </summary>
public sealed class TasksViewModel : ViewModelBase
{
    private readonly SupervisorClient _client;
    private readonly IUiDispatcher _dispatcher;
    private readonly Func<string?> _sessionId;
    private bool _hasTasks;
    private bool _isExpanded = true;

    public TasksViewModel(SupervisorClient client, IUiDispatcher dispatcher, Func<string?> sessionId)
    {
        _client = client;
        _dispatcher = dispatcher;
        _sessionId = sessionId;
        ToggleCommand = new RharnessCommand(() =>
        {
            IsExpanded = !IsExpanded;
            return Task.CompletedTask;
        }, dispatcher: dispatcher);
        if (client is null)
        {
            return; // view-model без канала (тесты)
        }

        client.TasksChanged += notification =>
        {
            if (notification.SessionId == _sessionId())
            {
                _ = RefreshAsync();
            }
        };
    }

    /// <summary>Идущие и ждущие в порядке харнеса.</summary>
    public ObservableCollection<TaskItemViewModel> Open { get; } = [];

    /// <summary>Всего задач в списке (с завершёнными).</summary>
    public int Total { get; private set; }

    /// <summary>Выполненные — в списке не перечисляются, только счётчик.</summary>
    public int Done { get; private set; }

    public bool HasTasks
    {
        get => _hasTasks;
        private set => Set(ref _hasTasks, value);
    }

    /// <summary>Развёрнутый список; свёрнутый — одна строка шапки.</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        private set => Set(ref _isExpanded, value);
    }

    public RharnessCommand ToggleCommand { get; }

    /// <summary>«7/19» — выполнено из всех.</summary>
    public string ProgressText => $"{Done}/{Total}";

    public void Apply(SessionTasksResult result)
    {
        Open.Clear();
        var open = new List<TaskItemViewModel>();
        var done = 0;
        foreach (var task in result.Tasks)
        {
            if (task.Status == TaskStatus.Completed)
            {
                done++;
            }
            else
            {
                open.Add(new TaskItemViewModel(task));
            }
        }

        foreach (var item in open)
        {
            Open.Add(item);
        }

        Total = result.Tasks.Length;
        Done = done;
        HasTasks = result.Tasks.Length > 0;
        RaiseChanged(nameof(Total), nameof(Done), nameof(ProgressText));
    }

    /// <summary>За свежим списком — в супервизор; у черновика и при ошибке (старый супервизор без tasks) — тихо.</summary>
    public async Task RefreshAsync()
    {
        if (_client is null || _sessionId() is not { } id)
        {
            _dispatcher.Post(() => Clear());
            return;
        }

        try
        {
            var result = await _client.Tasks.TasksAsync(id).ConfigureAwait(false);
            _dispatcher.Post(() => Apply(result));
        }
        catch (Exception)
        {
            // стикер — удобство: старый супервизор или обрыв канала не должны шуметь
        }
    }

    public void Clear()
    {
        Open.Clear();
        Total = 0;
        Done = 0;
        HasTasks = false;
        RaiseChanged(nameof(Total), nameof(Done), nameof(ProgressText));
    }
}
