using Rharness.Protocol;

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
/// </summary>
/// <param name="SilentFor">Сколько прошло с последнего события, пока идёт ход; null — ход не идёт или сессия умерла.</param>
/// <param name="IsSilent">«Молчит N мин»: ход идёт, а событий не было дольше порога <see cref="SessionManagerOptions.SilentAfter"/>.</param>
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
    string? EndReason,
    DateTime CreatedAt,
    DateTime? LastEventAt,
    bool TurnActive,
    bool WaitingForApproval,
    TimeSpan? SilentFor,
    bool IsSilent)
{
    /// <summary>Состояние на проводе; <c>starting</c> в список не попадает, но отображается как <c>running</c>.</summary>
    public SessionState State => Phase switch
    {
        SessionPhase.Idle => SessionState.Idle,
        SessionPhase.WaitingApproval => SessionState.Waiting,
        SessionPhase.Exited => SessionState.Exited,
        _ => SessionState.Running,
    };

    /// <summary>Строка <c>session/list</c> по протоколу (раздел 3): без внутренних полей здоровья.</summary>
    public SessionInfo ToInfo() => new(SessionId, Harness, AccountId, ProjectPath, Model, State, Pid, LastEventAt, WaitingForApproval, CreatedAt);
}
