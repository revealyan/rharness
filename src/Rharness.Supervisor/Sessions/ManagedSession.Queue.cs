using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Supervisor.Sessions;

/// <summary>Что сказал <see cref="ManagedSession.EnterSend"/>: реплика уходит в харнес сейчас / ждёт конца хода в очереди / процесс умер.</summary>
public enum SendAccess
{
    Sent,
    Queued,
    Died,
}

/// <summary>Результат <see cref="ManagedSession.EnterSend"/>: доступ и, для <see cref="SendAccess.Sent"/>, маркер реплики в транскрипте.</summary>
public readonly record struct SendEntry(SendAccess Access, UserMessageTicket? Ticket);

/// <summary>
/// Очередь отправки (R0.4, features 1.18/1.19): реплика, отправленная пока ход идёт, ждёт его конца — харнес её ещё
/// не получил. Насос отправляет первую после <c>turnEnd</c> (SessionPump.Queue.cs); <c>session/interrupt</c> возвращает
/// все ожидающие уведомлением <c>session/userMessageReturned</c> — «отправил, нажал Esc, не успело перевариться → вернулось
/// в инпут» (ответ владельца 6). Реплика, уже ушедшая харнесу, не возвращается: она в контексте (проверено живьём —
/// после прерывания модель помнит её дословно). Хранится под замком <see cref="ManagedSession._gate"/>.
/// </summary>
public sealed partial class ManagedSession
{
    private readonly Queue<(UserInput Input, DateTime At)> _pending = new();

    /// <summary><c>sendMessage</c>: ход свободен — ход начался, реплика в очередь транскрипта; идёт — в очередь отправки; умер → Died.</summary>
    public SendEntry EnterSend(UserInput input, DateTime at)
    {
        lock (_gate)
        {
            if (_lifecycle.IsExited)
            {
                return new SendEntry(SendAccess.Died, null);
            }

            if (_lifecycle.Phase == SessionPhase.Starting || _lifecycle.TurnActive)
            {
                _pending.Enqueue((input, at));
                return new SendEntry(SendAccess.Queued, null);
            }

            _lifecycle.TurnStarted();
            BeginTurnSignal();
            return new SendEntry(SendAccess.Sent, EnqueueUserMessage(input.Text, at, AttachmentInfo.FromAll(input.Attachments)));
        }
    }

    /// <summary>Сколько реплик ждут конца хода (не ушли харнесу).</summary>
    public int PendingCount
    {
        get
        {
            lock (_gate)
            {
                return _pending.Count;
            }
        }
    }

    /// <summary>
    /// Насос после <c>turnEnd</c>: первая реплика из очереди отправки — ход по ней начался. null — очереди нет, ход идёт,
    /// init ещё не пришёл или сессия умерла. В транскрипт реплика попадает после успешной записи в харнес (<see cref="SentToHarness"/>).
    /// </summary>
    public (UserInput Input, DateTime At)? TakePendingForSend()
    {
        lock (_gate)
        {
            if (_lifecycle.IsExited || _lifecycle.Phase == SessionPhase.Starting || _lifecycle.TurnActive || _pending.Count == 0)
            {
                return null;
            }

            var next = _pending.Dequeue();
            _lifecycle.TurnStarted();
            BeginTurnSignal();
            return next;
        }
    }

    /// <summary>Реплика из очереди отправки ушла в харнес — в транскрипт, перед первым событием её хода.</summary>
    public void SentToHarness(UserInput input, DateTime at) => EnqueueUserMessage(input.Text, at, AttachmentInfo.FromAll(input.Attachments));

    /// <summary>Все реплики из очереди отправки — по порядку постановки; очередь пустеет. Зовут <c>session/interrupt</c> и насос при смерти сессии.</summary>
    public IReadOnlyList<(UserInput Input, DateTime At)> ReturnPending()
    {
        lock (_gate)
        {
            List<(UserInput, DateTime)> taken = [];
            while (_pending.Count > 0)
            {
                taken.Add(_pending.Dequeue());
            }

            return taken;
        }
    }
}
