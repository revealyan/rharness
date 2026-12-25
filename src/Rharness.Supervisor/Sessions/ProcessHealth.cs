using Rharness.Protocol;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Здоровье процесса харнеса (блок Processes, docs/blocks.md): то, что сессия узнаёт из событий <c>processState</c>
/// (pid, код выхода, причина, хвост stderr — последние 4 КБ адаптер уже отрезал) и момент последнего события.
/// Всё меняется только из насоса событий сессии, читается из обработчиков — под замком <see cref="ManagedSession"/>.
/// </summary>
public sealed class ProcessHealth
{
    public int? Pid { get; private set; }

    public bool Exited { get; private set; }

    public int? ExitCode { get; private set; }

    /// <summary>Причина из <c>processState</c>: <c>closed</c> (закрыли мы), <c>exited</c> (умер сам).</summary>
    public string? ExitReason { get; private set; }

    /// <summary>Последние 4 КБ stderr — для <c>HANDSHAKE_TIMEOUT</c>, <c>PROCESS_DIED</c> и карточки «Процесс».</summary>
    public string? StderrTail { get; private set; }

    public DateTime? LastEventAt { get; private set; }

    /// <summary>Любое событие сессии сдвигает момент «последнего события».</summary>
    public void Touched(DateTime at) => LastEventAt = at;

    /// <summary><c>processState</c>: running → pid; exited → код, причина, хвост stderr (pid умершего не показываем).</summary>
    public void Apply(ProcessStateEvent evt)
    {
        if (evt.State == ProcessState.Running)
        {
            Pid = evt.Pid;
            return;
        }

        Exited = true;
        ExitCode = evt.ExitCode;
        ExitReason = evt.Reason;
        StderrTail = evt.StderrTail ?? StderrTail;
        Pid = null;
    }

    /// <summary>Сколько прошло с последнего события, пока идёт ход; null — событие ещё не приходило.</summary>
    public TimeSpan? SilentFor(DateTime now, bool turnActive) =>
        turnActive && !Exited && LastEventAt is { } last ? now - last : null;
}
