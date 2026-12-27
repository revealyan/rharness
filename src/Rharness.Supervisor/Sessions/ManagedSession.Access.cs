using Rharness.Protocol;

namespace Rharness.Supervisor.Sessions;

/// <summary>Доступ обработчиков методов к состоянию сессии: войти в ход, прервать, снимок для списка, освобождение.</summary>
public sealed partial class ManagedSession
{
    private int _disposed;

    /// <summary><c>sendMessage</c>: умерший → <see cref="SessionAccess.Died"/>; init ещё не пришёл или ход идёт → <see cref="SessionAccess.Busy"/>.</summary>
    public SessionAccess EnterTurn()
    {
        lock (_gate)
        {
            if (_lifecycle.IsExited)
            {
                return SessionAccess.Died;
            }

            if (_lifecycle.Phase == SessionPhase.Starting || _lifecycle.TurnActive)
            {
                return SessionAccess.Busy;
            }

            _lifecycle.TurnStarted();
            BeginTurnSignal();
            return SessionAccess.Ok;
        }
    }

    /// <summary>Сообщение не ушло в харнес — ход не начался.</summary>
    public void TurnAborted()
    {
        lock (_gate)
        {
            _lifecycle.TurnAborted();
        }
    }

    /// <summary>Есть ли что прерывать: идёт ход и процесс жив.</summary>
    public bool CanInterrupt()
    {
        lock (_gate)
        {
            return !_lifecycle.IsExited && _lifecycle.TurnActive;
        }
    }

    public SessionSnapshot Snapshot(DateTime now, TimeSpan silentAfter)
    {
        lock (_gate)
        {
            var silentFor = _health.SilentFor(now, _lifecycle.TurnActive);
            return new SessionSnapshot(
                SessionId, Harness, AccountId, ProjectPath, _lifecycle.Model, _lifecycle.Phase,
                _health.Pid, _health.ExitCode, _health.StderrTail, _lifecycle.EndReason,
                CreatedAt, _health.LastEventAt, _lifecycle.TurnActive, _lifecycle.WaitingForApproval,
                silentFor, silentFor is { } silent && silent >= silentAfter, _title, ParentId, _lifecycle.PermissionMode, false, ProjectId);
        }
    }

    /// <summary>Код и хвост stderr умершего процесса — для <c>PROCESS_DIED</c>.</summary>
    public (int? ExitCode, string? StderrTail) DeathDetails()
    {
        lock (_gate)
        {
            return (_health.ExitCode, _health.StderrTail);
        }
    }

    /// <summary>Снимает ожидающие апрувы (токен жизни) и убивает дерево процесса через адаптер; насос доживает сам. Повторно — ничего.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Lifetime.Cancel();
        await Adapter.DisposeAsync();
        Lifetime.Dispose();
    }
}
