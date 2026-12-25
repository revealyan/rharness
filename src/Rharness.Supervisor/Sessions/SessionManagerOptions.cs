namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Настройки блока Sessions: таймауты и лимиты из docs/protocol.md. Дефолты — спецификация; тесты уменьшают,
/// чтобы не ждать.
/// </summary>
public sealed record SessionManagerOptions
{
    /// <summary>Ожидание init харнеса после запуска; истёк → <c>HANDSHAKE_TIMEOUT</c>, процесс убит (раздел 3: 20 с).</summary>
    public TimeSpan InitTimeout { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>Ожидание решения человека по апруву; истёк → deny с reason timeout (раздел 5: 5 минут).</summary>
    public int ApprovalTimeoutMs { get; init; } = ApprovalBroker.DefaultTimeoutMs;

    /// <summary>Лимит живых сессий (starting / idle / running / waiting); превышен → <c>SUPERVISOR_BUSY</c>.</summary>
    public int MaxSessions { get; init; } = 4;

    /// <summary>Ход идёт, а событий не было дольше — флаг «молчит» в списке сессий (blocks.md: «молчит 10 мин»).</summary>
    public TimeSpan SilentAfter { get; init; } = TimeSpan.FromMinutes(10);

    public static SessionManagerOptions Default { get; } = new();
}
