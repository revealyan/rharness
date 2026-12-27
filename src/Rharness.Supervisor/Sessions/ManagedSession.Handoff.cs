using Rharness.Protocol;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Сигнал конца хода (R0.5c, перенос сессии): <see cref="TurnEnded"/> завершается на <c>turnEnd</c>, смерти процесса или
/// <c>sessionEnd</c> и пересоздаётся с началом следующего хода. Перенос берёт его после отправки промпта-саммари
/// (ход уже начался — сигнал относится к нему) и ждёт до таймаута; насос подаёт событие в выжимку переписки до этого сигнала,
/// поэтому текст хода (<see cref="SessionTranscript.LastTurnText"/>) уже готов. Под замком <see cref="_gate"/>.
/// </summary>
public sealed partial class ManagedSession
{
    private TaskCompletionSource _turnEnded = NewTurnSignal();

    /// <summary>Текущий ход кончился (или уже кончился) — то же событие, что закрывает <see cref="SessionLifecycle.TurnActive"/>.</summary>
    public Task TurnEnded
    {
        get
        {
            lock (_gate)
            {
                return _turnEnded.Task;
            }
        }
    }

    /// <summary>Новый ход: сигнал конца пересоздаётся, если прошлый уже завершён (иначе ход и так идёт).</summary>
    private void BeginTurnSignal()
    {
        if (_turnEnded.Task.IsCompleted)
        {
            _turnEnded = NewTurnSignal();
        }
    }

    private void SignalTurnEnded()
    {
        _turnEnded.TrySetResult();
    }

    private static TaskCompletionSource NewTurnSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
