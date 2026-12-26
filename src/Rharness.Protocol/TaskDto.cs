namespace Rharness.Protocol;

/// <summary>Статус задачи — как у харнеса: <c>pending</c> · <c>inProgress</c> · <c>completed</c> (стикер «Задачи», features 3.4).</summary>
public enum TaskStatus { Pending, InProgress, Completed }

/// <summary>Откуда взялись задачи: <c>todo</c> — инструмент <c>TodoWrite</c> (старые модели), <c>task</c> — Task*-инструменты (<c>TaskCreate</c>/<c>TaskUpdate</c>).</summary>
public enum TaskSource { Todo, Task }

/// <summary>
/// Одна задача сессии. Для <c>TodoWrite</c> список приходит целиком и id — номер строки; для Task*-инструментов
/// id — номер задачи харнеса («Task #N created»). <see cref="Content"/> — <c>content</c> (<c>TodoWrite</c>) или <c>subject</c> (Task*).
/// </summary>
/// <param name="ActiveForm">Подсказка «что делается сейчас» (<c>activeForm</c> харнеса); null — харнес не дал.</param>
/// <param name="UpdatedAt">Момент последнего изменения этой задачи.</param>
public sealed record SessionTask(string Id, string Content, TaskStatus Status, DateTime UpdatedAt, string? ActiveForm = null);

/// <summary><c>params</c> запроса <c>session/tasks</c>.</summary>
public sealed record SessionTasksParams(string SessionId);

/// <summary>
/// <c>result</c> запроса <c>session/tasks</c>: стикер целиком. У харнеса без задач — пусто и <see cref="Source"/> null;
/// работает и для закрытых сессий (задачи читаются из нашего хранилища).
/// </summary>
/// <param name="Tasks">В порядке харнеса: создания (Task*) или строк (TodoWrite); завершённые остаются в списке — стикер считает их сам.</param>
/// <param name="UpdatedAt">Момент последнего изменения списка; null — задач не было.</param>
/// <param name="Source">Каким инструментом харнес ведёт задачи; null — ни одного вызова не было.</param>
public sealed record SessionTasksResult(SessionTask[] Tasks, DateTime? UpdatedAt = null, TaskSource? Source = null);

/// <summary>Уведомление <c>session/tasksChanged</c>: задачи сессии изменились — за свежим списком идти в <c>session/tasks</c>.</summary>
public sealed record SessionTasksChangedNotification(string SessionId);
