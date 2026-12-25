using Rharness.Protocol;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Host;

/// <summary><c>foreign/*</c> (R0.3b, docs/protocol.md, раздел 3): регистрация методов чужих сессий — composition root вызывает после <see cref="SupervisorMethods.CreateRouter"/>.</summary>
public static class SupervisorMethodsForeign
{
    public static void RegisterForeign(this MethodRouter router, ForeignSessions foreign)
    {
        router.Register<ForeignListParams, ForeignListResult>(Methods.ForeignList, foreign.ListAsync);
        router.Register<ForeignImportParams, ForeignImportResult>(Methods.ForeignImport, foreign.ImportAsync);
        router.Register<ForeignForgetParams, EmptyResult>(Methods.ForeignForget, foreign.ForgetAsync);
    }
}
