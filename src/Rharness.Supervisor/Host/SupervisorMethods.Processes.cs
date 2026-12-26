using Rharness.Protocol;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Host;

/// <summary>
/// R0.6: процессы и порты сессий (features 3.8) — блок Sessions + <c>Processes/</c>; снимки по подписке шлёт цикл
/// <see cref="SessionManager"/> (<c>process/snapshot</c>) через <see cref="OutboundCalls"/>.
/// </summary>
public static partial class SupervisorMethods
{
    public static void RegisterProcesses(this MethodRouter router, SessionManager sessions)
    {
        router.Register<SessionFilterParams, ProcessListResult>(Methods.ProcessList, sessions.ProcessesAsync);
        router.Register<SessionFilterParams, PortsListResult>(Methods.PortsList, sessions.PortsAsync);
        router.Register<ProcessWatchParams, EmptyResult>(Methods.ProcessWatch, sessions.WatchAsync);
        router.Register<ProcessUnwatchParams, EmptyResult>(Methods.ProcessUnwatch, sessions.UnwatchAsync);
    }
}
