using Rharness.Protocol;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Что супервизор знает о себе (R0.8c, страница «О супервизоре»): режим (АДР-002 — в R0.8 всегда <c>child</c>, поле
/// готово к standalone), pid, версия, время старта, пути данных, живые сессии, хвост лога. Выход — через
/// <see cref="Shutdown"/>: <c>supervisor/shutdown</c> закрывает сессии, ставит сигнал — хост выходит с кодом 0.
/// Собирается в composition root; в тестах — с любыми путями и своим кольцом лога.
/// </summary>
public sealed class SupervisorLifecycle(
    SupervisorMode mode,
    int pid,
    DateTime startedAt,
    string dataDir,
    string dbPath,
    Func<int> liveSessions,
    RingTextWriter? log,
    ShutdownSignal shutdown)
{
    /// <summary>Хвост по умолчанию — как <c>tail -n 200</c>.</summary>
    public const int DefaultTailLines = 200;

    public const int MaxTailLines = RingTextWriter.DefaultCapacity;

    /// <summary>Child-режим, этот процесс, старт — сейчас, без лога; пути — «не заданы». Для реестра без composition root (тесты).</summary>
    public static SupervisorLifecycle Ephemeral(Sessions.SessionManager sessions) =>
        new(SupervisorMode.Child, Environment.ProcessId, DateTime.UtcNow, string.Empty, string.Empty,
            () => LiveSessions(sessions), null, new ShutdownSignal());

    /// <summary>Живые сессии менеджера — то, что покажет <c>supervisor/status</c> и что закроет <c>shutdown</c>.</summary>
    public static int LiveSessions(Sessions.SessionManager sessions) =>
        sessions.List().Count(s => s.State != SessionState.Exited);

    public SupervisorMode Mode => mode;

    public DateTime StartedAt => startedAt;

    /// <summary>Сигнал выхода — общий с <see cref="RpcHost"/>.</summary>
    public ShutdownSignal Shutdown => shutdown;

    public SupervisorStatusResult Status() => StatusAt(DateTime.UtcNow);

    /// <summary><c>supervisor/status</c>; <paramref name="now"/> — чтобы считать аптайм (в тестах задан).</summary>
    public SupervisorStatusResult StatusAt(DateTime now) =>
        new(mode, pid, SupervisorInfo.Version, startedAt, (long)Math.Max(0, (now - startedAt).TotalMilliseconds), dataDir, dbPath, liveSessions());

    /// <summary><c>supervisor/logs/tail</c>: последние <paramref name="lines"/> строк (null — <see cref="DefaultTailLines"/>), 1…<see cref="MaxTailLines"/>.</summary>
    public SupervisorLogsTailResult LogsTail(int? lines)
    {
        var count = lines ?? DefaultTailLines;
        if (count < 1 || count > MaxTailLines)
        {
            throw new RpcException(HostErrors.InvalidParams("lines", "outOfRange"));
        }

        return new SupervisorLogsTailResult(log?.Tail(count).ToArray() ?? []);
    }

    /// <summary><c>supervisor/restart</c>: в child-режиме супервизор сам себя не перезапускает — это делает оболочка.</summary>
    public SupervisorRestartResult Restart() => mode switch
    {
        SupervisorMode.Child => new(false, "child mode — оболочка перезапускает супервизор"),
        _ => new(false, "standalone restart — R0.10"),
    };
}
