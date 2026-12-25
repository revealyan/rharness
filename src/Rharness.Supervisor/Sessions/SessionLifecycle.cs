using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Жизненный цикл одной сессии (блок Processes → Lifecycle, docs/blocks.md): фаза, признак идущего хода,
/// ожидающий апрув, модель из init. Переходы — только из событий адаптера через <see cref="Apply"/>,
/// плюс <see cref="Initialized"/> (init получен) и <see cref="TurnStarted"/> (<c>sendMessage</c>).
/// Потокобезопасность — замок <see cref="ManagedSession"/>, сам класс не синхронизируется.
/// </summary>
public sealed class SessionLifecycle
{
    private readonly HashSet<string> _allowedTools = new(StringComparer.Ordinal);

    /// <summary>После запуска процесса и до init; в <c>session/list</c> сессия в этой фазе не показывается.</summary>
    public SessionPhase Phase { get; private set; } = SessionPhase.Starting;

    /// <summary>Идёт ход (от <c>sendMessage</c>/<c>prompt</c> до <c>turnEnd</c>) — <c>SESSION_BUSY</c> для нового сообщения.</summary>
    public bool TurnActive { get; private set; }

    public bool WaitingForApproval { get; private set; }

    public string? Model { get; private set; }

    /// <summary>Режим прав, в котором харнес реально стартовал (из init) — для строки хранилища.</summary>
    public PermissionMode? PermissionMode { get; private set; }

    /// <summary>Причина из <c>sessionEnd</c>: <c>closed</c> · <c>processExited</c> · <c>error</c>.</summary>
    public SessionEndReason? EndReason { get; private set; }

    public bool IsExited => Phase == SessionPhase.Exited;

    /// <summary>Init получен: модель и права известны; с промптом в спеке первый ход уже идёт.</summary>
    public void Initialized(HarnessInit init, bool promptSent)
    {
        Model = init.Model;
        PermissionMode = init.PermissionMode;
        if (Phase == SessionPhase.Starting)
        {
            TurnActive |= promptSent;
            Phase = TurnActive ? SessionPhase.Running : SessionPhase.Idle;
        }
    }

    /// <summary>Новое сообщение: ход начался (из waitingApproval не выходим — апрув всё ещё ждёт).</summary>
    public void TurnStarted()
    {
        TurnActive = true;
        if (Phase is SessionPhase.Idle or SessionPhase.Running)
        {
            Phase = SessionPhase.Running;
        }
    }

    /// <summary>Откат <see cref="TurnStarted"/>, если сообщение в харнес так и не ушло.</summary>
    public void TurnAborted() => TurnActive = false;

    public void Apply(SessionEvent evt)
    {
        switch (evt)
        {
            case ProcessStateEvent { State: ProcessState.Exited }:
                Exited();
                break;
            case ApprovalEvent { Status: ApprovalStatus.Pending }:
                WaitingForApproval = true;
                if (Phase is SessionPhase.Running or SessionPhase.Idle)
                {
                    Phase = SessionPhase.WaitingApproval;
                }

                break;
            case ApprovalEvent { Status: ApprovalStatus.Resolved }:
                WaitingForApproval = false;
                if (Phase == SessionPhase.WaitingApproval)
                {
                    Phase = TurnActive ? SessionPhase.Running : SessionPhase.Idle;
                }

                break;
            case TurnEndEvent:
                TurnActive = false;
                if (Phase is SessionPhase.Running or SessionPhase.WaitingApproval)
                {
                    Phase = SessionPhase.Idle;
                }

                break;
            case SessionEndEvent end:
                EndReason = end.Reason;
                Exited();
                break;
            case ToolStartEvent or TextDeltaEvent or ThinkingDeltaEvent:
                // событие хода до того, как init обработан (init и первый ход идут подряд) — ход уже идёт
                if (Phase == SessionPhase.Starting)
                {
                    TurnStarted();
                }

                break;
        }
    }

    /// <summary><c>allowForSession</c> / <c>allowAlways</c>: этот инструмент в сессии больше не спрашиваем (раздел 5).</summary>
    public void AllowTool(string tool) => _allowedTools.Add(tool);

    public bool IsToolAllowed(string tool) => _allowedTools.Contains(tool);

    private void Exited()
    {
        Phase = SessionPhase.Exited;
        TurnActive = false;
        WaitingForApproval = false;
    }
}
