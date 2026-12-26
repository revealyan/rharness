using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Задачи стикера (features 3.4, R0.6): <c>session/tasks</c> отдаёт состояние живой сессии из памяти
/// (<see cref="SessionTaskTracker"/>), закрытой — из хранилища; изменение списка насос объявляет уведомлением
/// <c>session/tasksChanged</c> (SessionPump). Работа синхронная, ошибка уходит в задачу — как у остальных методов.
/// </summary>
public sealed partial class SessionManager
{
    public Task<SessionTasksResult> TasksAsync(SessionTasksParams parms, CancellationToken ct) =>
        Guard(() => Task.FromResult(Tasks(parms)));

    private SessionTasksResult Tasks(SessionTasksParams parms)
    {
        var live = FindKnown(parms.SessionId);
        var state = live is not null ? live.Tasks.State : store.LoadTasks(parms.SessionId);
        return new SessionTasksResult(state.Tasks.ToArray(), state.UpdatedAt, state.Source);
    }
}
