using Rharness.Protocol;

namespace Rharness.Supervisor.Storage;

/// <summary>
/// Строка <c>sessions</c> — всё, что мы знаем о сессии вне её процесса (R0.5, развилка 4 закрыта: наша база —
/// источник правды, родное хранилище харнеса — кэш). Живой сессии соответствует <c>SessionSnapshot</c> из памяти;
/// после перезапуска супервизора строка остаётся и уходит в <c>session/list</c> с <c>state: exited</c>.
/// </summary>
/// <param name="Id">Наш id (<c>s_…</c>), первичный ключ.</param>
/// <param name="State">Последнее состояние на проводе: idle · running · waiting · exited.</param>
/// <param name="Title">Имя: первая строка промпта, унаследованное от родителя (resume) или ручное (<c>session/rename</c>).</param>
/// <param name="HarnessSessionId">Id сессии самого харнеса (у Claude Code — UUID из init) — ключ для <c>--resume</c>.</param>
/// <param name="ParentId">Чья это продолжение: наш id сессии, которую продолжили через <c>resumeSessionId</c>.</param>
/// <param name="ExitCode">Код выхода умершего процесса; null — жива или кода нет.</param>
/// <param name="EndReason">Причина из <c>sessionEnd</c>: <c>closed</c> · <c>processExited</c> · <c>error</c>.</param>
/// <param name="ArchivedAt">R0.3: когда убрали в архив (скрыта из списка, история читается); null — в списке.</param>
/// <param name="ProjectId">R0.3: проект сайдбара по <c>project_path</c> на момент старта; null — «прочая папка» или проект убран из списка.</param>
/// <param name="Source">Откуда строка (R0.3b): null = запущена у нас (<c>live</c>), <c>imported</c> — из родного хранилища харнеса
/// через <c>foreign/import</c> (у таких <c>state = exited</c>, <c>endReason</c> пуст, продолжаются как обычные).</param>
/// <param name="TitleManual">R0.5c: имя поставил человек (<c>session/rename</c>) — фоновый микрозапрос имени его не перезаписывает.</param>
public sealed record SessionRecord(
    string Id,
    string Harness,
    string AccountId,
    string ProjectPath,
    SessionState State,
    DateTime CreatedAt,
    string? Title = null,
    string? Model = null,
    PermissionMode? PermissionMode = null,
    DateTime? LastEventAt = null,
    string? HarnessSessionId = null,
    string? ParentId = null,
    int? ExitCode = null,
    SessionEndReason? EndReason = null,
    DateTime? ArchivedAt = null,
    string? ProjectId = null,
    SessionSource? Source = null,
    bool TitleManual = false);

/// <summary>Строка <c>events</c>: конверт события как он ушёл в канал (<see cref="SessionEvent"/> JSON с <c>kind</c> первым).</summary>
public sealed record StoredEvent(string SessionId, long Seq, DateTime At, string Kind, string Json);
