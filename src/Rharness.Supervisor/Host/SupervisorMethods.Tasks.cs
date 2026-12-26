using Rharness.Protocol;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Host;

/// <summary>
/// R0.6: задачи стикера (features 3.4) и меню команд сессии (3.10) — блок Sessions; уведомление <c>session/tasksChanged</c>
/// шлёт насос (SessionPump) через <see cref="OutboundCalls"/>.
/// </summary>
public static partial class SupervisorMethods
{
    public static void RegisterTasks(this MethodRouter router, SessionManager sessions)
    {
        router.Register<SessionTasksParams, SessionTasksResult>(Methods.SessionTasks, sessions.TasksAsync);
        router.Register<SessionCommandsParams, SessionCommandsResult>(Methods.SessionCommands, sessions.CommandsAsync);
        router.Register<SessionCommandParams, EmptyResult>(Methods.SessionCommand, sessions.CommandAsync);
    }
}
