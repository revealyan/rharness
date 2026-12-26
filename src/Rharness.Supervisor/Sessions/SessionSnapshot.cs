using Rharness.Protocol;
using Rharness.Supervisor.Storage;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Фаза сессии внутри супервизора (блок Sessions, docs/blocks.md). Наружу — <see cref="SessionState"/> протокола:
/// <c>starting</c> — процесс запущен, init ещё не пришёл (оболочке сессия ещё не показана);
/// <c>waitingApproval</c> — ход идёт и есть ожидающий апрув; <c>exited</c> — процесс умер или сессия закрыта.
/// </summary>
public enum SessionPhase
{
    Starting,
    Idle,
    Running,
    WaitingApproval,
    Exited,
}

/// <summary>
/// Снимок сессии для <c>session/list</c> и карточки «Процесс»: строка протокола плюс здоровье
/// (код выхода, хвост stderr, возраст последнего события). Неизменяемый — списки отдаются без блокировок.
/// С R0.5 бывает двух видов: живая сессия из памяти (<see cref="ManagedSession.Snapshot"/>) и строка хранилища
/// (<see cref="FromRecord"/>) — закрытая или умершая, пережившая перезапуск супервизора.
/// </summary>
/// <param name="Title">Имя: первый промпт, унаследованное при resume или ручное.</param>
/// <param name="ParentId">Чья продолжение (<c>resumeSessionId</c> старта).</param>
/// <param name="PermissionMode">Режим прав из init; у строки хранилища — из сохранённой спеки.</param>
/// <param name="SilentFor">Сколько прошло с последнего события, пока идёт ход; null — ход не идёт или сессия умерла.</param>
/// <param name="IsSilent">«Молчит N мин»: ход идёт, а событий не было дольше порога <see cref="SessionManagerOptions.SilentAfter"/>.</param>
/// <param name="Archived">R0.3: строка в архиве (скрыта из списка без <c>includeArchived</c>); у живой всегда false.</param>
/// <param name="ProjectId">R0.3: проект сайдбара, к которому привязана строка; null — «прочая папка».</param>
/// <param name="Source">Откуда строка: <c>live</c> — в памяти или закрытая после нашей сессии, <c>imported</c> — импортирована из родного
/// хранилища харнеса (R0.3b).</param>
public sealed record SessionSnapshot(
    string SessionId,
    string Harness,
    string AccountId,
    string ProjectPath,
    string? Model,
    SessionPhase Phase,
    int? Pid,
    int? ExitCode,
    string? StderrTail,
    SessionEndReason? EndReason,
    DateTime CreatedAt,
    DateTime? LastEventAt,
    bool TurnActive,
    bool WaitingForApproval,
    TimeSpan? SilentFor,
    bool IsSilent,
    string? Title = null,
    string? ParentId = null,
    PermissionMode? PermissionMode = null,
    bool Archived = false,
    string? ProjectId = null,
    SessionSource Source = SessionSource.Live)
{
    /// <summary>Состояние на проводе; <c>starting</c> в список не попадает, но отображается как <c>running</c>.</summary>
    public SessionState State => WireState(Phase);

    /// <summary>Фаза → <see cref="SessionState"/> протокола.</summary>
    public static SessionState WireState(SessionPhase phase) => phase switch
    {
        SessionPhase.Idle => SessionState.Idle,
        SessionPhase.WaitingApproval => SessionState.Waiting,
        SessionPhase.Exited => SessionState.Exited,
        _ => SessionState.Running,
    };

    /// <summary>Строка <c>session/list</c> по протоколу (раздел 3): без внутренних полей здоровья.</summary>
    public SessionInfo ToInfo() =>
        new(SessionId, Harness, AccountId, ProjectPath, Model, State, Pid, LastEventAt, WaitingForApproval, CreatedAt, Title, ParentId, EndReason, Archived, ProjectId, Source);

    /// <summary>
    /// Строка хранилища → снимок. Состояние всегда <c>exited</c>: раз строки нет среди живых, её процесс умер
    /// вместе с прошлым супервизором — даже если в базе осталось <c>running</c> (убит, а не закрыт по EOF).
    /// Импортированной строке (R0.3b) причина конца не выдумывается: <c>endReason</c> остаётся пустым.
    /// </summary>
    public static SessionSnapshot FromRecord(SessionRecord record) => new(
        record.Id, record.Harness, record.AccountId, record.ProjectPath, record.Model, SessionPhase.Exited,
        null, record.ExitCode, null, record.EndReason ?? (record.Source == SessionSource.Imported ? null : SessionEndReason.ProcessExited),
        record.CreatedAt, record.LastEventAt, false, false, null, false, record.Title, record.ParentId, record.PermissionMode,
        record.ArchivedAt is not null, record.ProjectId, record.Source ?? SessionSource.Live);
}
