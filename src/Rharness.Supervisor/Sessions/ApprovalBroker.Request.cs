using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Фоновая часть брокера: ожидание решения оболочки по одному апруву и передача решения адаптеру.
/// Задача запускается насосом и не блокирует его — события за апрувом идут в канал, пока человек думает.
/// </summary>
public sealed partial class ApprovalBroker
{
    /// <summary>Ожидающий апрув одной сессии: событие, отмена ожидания (закрытие сессии), признак «решение уже передано».</summary>
    private sealed class Pending(ManagedSession session, ApprovalEvent evt)
    {
        public ManagedSession Session { get; } = session;

        public ApprovalEvent Event { get; } = evt;

        public CancellationTokenSource Cancellation { get; } = CancellationTokenSource.CreateLinkedTokenSource(session.Lifetime.Token);

        public bool Answered { get; set; }
    }

    private Task BeginAsync(ManagedSession session, ApprovalEvent evt, bool answered)
    {
        Pending pending;
        lock (_gate)
        {
            pending = new Pending(session, evt) { Answered = answered };
            _pending[evt.ApprovalId] = pending;
        }

        // фон: насос событий не ждёт решения человека (до 5 минут) — иначе транскрипт встаёт
        _ = BackgroundAsync(answered ? AutoAllowAsync(pending) : RequestAsync(pending));
        return Task.CompletedTask;
    }

    /// <summary>Фоновая задача брокера не должна ронять процесс непойманным исключением.</summary>
    private static async Task BackgroundAsync(Task work)
    {
        try
        {
            await work;
        }
        catch (Exception)
        {
            // уже обработано внутри; здесь — страховка
        }
    }

    private async Task RequestAsync(Pending pending)
    {
        var evt = pending.Event;
        var parms = new ApprovalRequestParams(evt.ApprovalId, evt.SessionId, evt.Tool, evt.Input, evt.Description, defaultTimeoutMs);
        ApprovalOutcome outcome;
        try
        {
            outcome = await outbound.RequestApprovalAsync(parms, pending.Cancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return; // харнес закрыл апрув сам или сессия закрывается — отвечать некому
        }
        catch (Exception)
        {
            // канал сломан — оболочка запроса не увидит; харнесу отказ, чтобы ход не висел
            lock (_gate)
            {
                pending.Answered = true;
            }

            await AnswerAsync(pending, ApprovalDecision.Deny);
            return;
        }

        lock (_gate)
        {
            pending.Answered = true;
            if (outcome.Reason == ApprovalReason.Timeout)
            {
                _timedOut[evt.ApprovalId] = pending.Session;
            }
        }

        await AnswerAsync(pending, outcome.Decision);
    }

    /// <summary>Инструмент уже разрешён на сессию: спросить оболочку нечего, харнесу сразу allow.</summary>
    private static Task AutoAllowAsync(Pending pending) => AnswerAsync(pending, ApprovalDecision.AllowForSession);

    /// <summary>Решение → адаптер; адаптер не ждёт этот апрув (ход прерван в тот же момент) или процесс уже уходит — ничего не делаем.</summary>
    private static async Task AnswerAsync(Pending pending, ApprovalDecision decision)
    {
        try
        {
            await pending.Session.Adapter.RespondApprovalAsync(pending.Event.ApprovalId, decision, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // адаптер уже закрыл апрув или stdin харнеса недоступен — далее processState/sessionEnd
        }
    }
}
