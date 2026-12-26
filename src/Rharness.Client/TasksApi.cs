using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Задачи стикера (features 3.4, R0.6): <c>session/tasks</c> — список сессии целиком (живой — из памяти супервизора,
/// закрытой — из хранилища). Об изменении супервизор объявляет уведомлением <c>session/tasksChanged</c>
/// (<see cref="SupervisorClient.TasksChanged"/>) — за свежим списком идут сюда, payload в уведомлении нет.
/// </summary>
public sealed class TasksApi(RpcConnection connection)
{
    /// <summary>Стикер сессии: задачи в порядке харнеса, источник (<c>todo</c>/<c>task</c>) и момент изменения; у сессии без задач — пусто.</summary>
    public Task<SessionTasksResult> TasksAsync(string sessionId, CancellationToken ct = default) =>
        connection.CallAsync<SessionTasksResult>(Methods.SessionTasks, new SessionTasksParams(sessionId).ToJson(), ct);
}
