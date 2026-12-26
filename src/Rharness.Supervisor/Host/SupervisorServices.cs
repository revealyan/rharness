using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Storage;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Блоки R0.8c для реестра методов: <c>supervisor/*</c> — <see cref="SupervisorLifecycle"/>, <c>storage/*</c> —
/// <see cref="StorageAdmin"/>. Собирает composition root; тесты реестра без блоков получают lifecycle по умолчанию
/// (<see cref="SupervisorLifecycle.Ephemeral"/>), а <c>storage/*</c> — заглушки NOT_SUPPORTED.
/// </summary>
public sealed record SupervisorServices(SupervisorLifecycle Lifecycle, StorageAdmin? Storage = null)
{
    /// <summary>Жизненный цикл на дефолтах: child, этот процесс, без лога, пути — «не заданы»; хранилища нет.</summary>
    public static SupervisorServices Default(SessionManager sessions) => new(SupervisorLifecycle.Ephemeral(sessions));
}
