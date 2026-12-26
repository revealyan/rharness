namespace Rharness.Protocol;

/// <summary>Как запущен супервизор (АДР-002): <see cref="Child"/> — потомок оболочки, канал stdio; <see cref="Standalone"/> — слушает адрес (R0.10).</summary>
public enum SupervisorMode { Child, Standalone }

/// <summary><c>result</c> запроса <c>supervisor/status</c> — страница «О супервизоре» и диагностика.</summary>
/// <param name="Mode"><see cref="SupervisorMode"/>; в R0.8 всегда <c>child</c>, поле готово к standalone.</param>
/// <param name="Pid">PID процесса супервизора.</param>
/// <param name="Version">Семвер — тот же, что в <c>initialize.supervisorVersion</c>.</param>
/// <param name="StartedAt">Когда процесс стартовал, UTC.</param>
/// <param name="UptimeMs">Сколько работает, мс.</param>
/// <param name="DataDir">Каталог данных (<c>%LOCALAPPDATA%\rharness-data</c> или <c>--root</c>).</param>
/// <param name="DbPath">Файл базы транскриптов (<c>rharness.db</c>).</param>
/// <param name="SessionsLive">Живые сессии прямо сейчас (idle · running · waiting).</param>
/// <param name="LogPath">Файл лога; null — лог только в stderr (child-режим: его читает оболочка).</param>
public sealed record SupervisorStatusResult(
    SupervisorMode Mode,
    int Pid,
    string Version,
    DateTime StartedAt,
    long UptimeMs,
    string DataDir,
    string DbPath,
    int SessionsLive,
    string? LogPath = null);

/// <summary><c>params</c> запроса <c>supervisor/shutdown</c>.</summary>
/// <param name="GraceMs">Сколько ждать закрытия сессий (kill-tree каждой), прежде чем выйти всё равно; null — 5000.</param>
public sealed record SupervisorShutdownParams(int? GraceMs = null);

/// <summary><c>result</c> запроса <c>supervisor/shutdown</c>: уходит <b>до</b> выхода процесса.</summary>
/// <param name="ClosedSessions">Сколько живых сессий было закрыто.</param>
/// <param name="ExitCode">Код, с которым супервизор выйдет сразу после ответа (0 — корректный выход).</param>
public sealed record SupervisorShutdownResult(int ClosedSessions, int ExitCode);

/// <summary><c>result</c> запроса <c>supervisor/restart</c> — честно: в child-режиме перезапускает оболочка (закрыв stdin и spawned заново).</summary>
/// <param name="RestartSupported">false — супервизор сам не перезапускается.</param>
/// <param name="Reason">Почему не поддержано — для лога / подписи.</param>
public sealed record SupervisorRestartResult(bool RestartSupported, string? Reason);

/// <summary><c>params</c> запроса <c>supervisor/logs/tail</c>.</summary>
/// <param name="Lines">Сколько последних строк (1–2000); null — 200.</param>
public sealed record SupervisorLogsTailParams(int? Lines = null);

/// <summary><c>result</c> запроса <c>supervisor/logs/tail</c>: последние строки лога супервизора по порядку — то же, что он пишет в stderr.</summary>
public sealed record SupervisorLogsTailResult(string[] Lines);
