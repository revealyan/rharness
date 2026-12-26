using Rharness.Protocol;

namespace Rharness.Supervisor.Storage;

/// <summary>
/// Снимок задач сессии (стикер «Задачи», features 3.4): список в порядке харнеса, источник (<c>todo</c> / <c>task</c>;
/// null — инструментов задач не было) и момент последнего изменения. Так задачи лежат в памяти живой сессии
/// (<c>SessionTaskTracker</c>) и читаются из таблицы <c>session_tasks</c> для закрытой.
/// </summary>
public sealed record SessionTasksState(IReadOnlyList<SessionTask> Tasks, TaskSource? Source, DateTime? UpdatedAt);
