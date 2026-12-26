using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Блоки R0.8c для реестра методов: <c>supervisor/*</c> — <see cref="SupervisorLifecycle"/>. Собирает composition root;
/// тесты реестра без блока получают lifecycle по умолчанию (<see cref="SupervisorLifecycle.Ephemeral"/>).
/// </summary>
public sealed record SupervisorServices(SupervisorLifecycle Lifecycle)
{
    /// <summary>Жизненный цикл на дефолтах: child, этот процесс, без лога, пути — «не заданы».</summary>
    public static SupervisorServices Default(SessionManager sessions) => new(SupervisorLifecycle.Ephemeral(sessions));
}
