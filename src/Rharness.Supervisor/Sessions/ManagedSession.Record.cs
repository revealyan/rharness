using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Storage;

namespace Rharness.Supervisor.Sessions;

/// <summary>Состояние → наружу: проводное <see cref="State"/>, init (модель, права, id харнеса), строка хранилища, память о разрешённых инструментах.</summary>
public sealed partial class ManagedSession
{
    /// <summary>Состояние на проводе — его насос пишет в хранилище вместе с каждым событием.</summary>
    public SessionState State
    {
        get
        {
            lock (_gate)
            {
                return SessionSnapshot.WireState(_lifecycle.Phase);
            }
        }
    }

    /// <summary>Первое <c>processState</c>-событие применено насосом (pid известен или процесс уже умер).</summary>
    public Task ProcessStateSeen => _processStateSeen.Task;

    /// <summary>Модель из init — запасная для фоновых микрозапросов (R0.5c), если маленькую выбрать не из чего.</summary>
    public string? Model
    {
        get
        {
            lock (_gate)
            {
                return _lifecycle.Model;
            }
        }
    }

    private readonly TaskCompletionSource _processStateSeen = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Насос применяет событие: переход фазы, здоровье процесса, момент последнего события, сигнал конца хода.</summary>
    public void Apply(SessionEvent evt)
    {
        lock (_gate)
        {
            _lifecycle.Apply(evt);
            if (evt is ProcessStateEvent process)
            {
                _health.Apply(process);
                _processStateSeen.TrySetResult();
            }

            _health.Touched(evt.At);
            if (evt is TurnEndEvent or SessionEndEvent or ProcessStateEvent { State: ProcessState.Exited })
            {
                SignalTurnEnded();
            }
        }
    }

    public void Initialized(HarnessInit init)
    {
        lock (_gate)
        {
            HarnessSessionId = string.IsNullOrEmpty(init.HarnessSessionId) ? null : init.HarnessSessionId;
            _lifecycle.Initialized(init, PromptSent);
        }
    }

    /// <summary>Строка хранилища целиком — для <c>Save</c> после init; дальше её обновляют <c>Append</c> и <c>SetTitle</c>.</summary>
    public SessionRecord Record()
    {
        lock (_gate)
        {
            return new SessionRecord(
                SessionId, Harness, AccountId, ProjectPath, State, CreatedAt, _title, _lifecycle.Model, _lifecycle.PermissionMode,
                _health.LastEventAt, HarnessSessionId, ParentId, _health.ExitCode, _lifecycle.EndReason, null, ProjectId, null, _titleManual);
        }
    }

    public bool IsToolAllowed(string tool)
    {
        lock (_gate)
        {
            return _lifecycle.IsToolAllowed(tool);
        }
    }

    public void AllowTool(string tool)
    {
        lock (_gate)
        {
            _lifecycle.AllowTool(tool);
        }
    }
}
