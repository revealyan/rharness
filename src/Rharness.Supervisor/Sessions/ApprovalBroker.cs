using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Брокер апрувов (блок Sessions, docs/protocol.md раздел 5): событие <c>approval pending</c> от адаптера →
/// запрос <c>approval/request</c> оболочке (таймаут → deny) → <c>RespondApprovalAsync</c> адаптеру; ответ человека
/// приходит методом <c>approval/respond</c> → <see cref="Resolve"/>. Один брокер на все сессии: <c>approvalId</c>
/// приходит в respond без sessionId. <c>allowForSession</c>/<c>allowAlways</c> запоминается в сессии — тот же
/// инструмент больше не спрашиваем. Ничего не блокирует: запрос ждёт решения в фоновой задаче, насос событий свободен.
/// </summary>
public sealed class ApprovalBroker(OutboundCalls outbound, int defaultTimeoutMs = ApprovalBroker.DefaultTimeoutMs)
{
    /// <summary>Дефолт таймаута из раздела 5: 5 минут — человек может отойти.</summary>
    public const int DefaultTimeoutMs = 300_000;

    private readonly object _gate = new();
    private readonly Dictionary<string, Pending> _pending = new(StringComparer.Ordinal);

    // апрувы, закрытые по таймауту: id → сессия; поздний respond → APPROVAL_EXPIRED, resolved-событие получает reason timeout
    private readonly Dictionary<string, ManagedSession> _timedOut = new(StringComparer.Ordinal);

    /// <summary>Ожидающий апрув одной сессии: событие, отмена ожидания (закрытие сессии), признак «решение уже передано».</summary>
    private sealed class Pending(ManagedSession session, ApprovalEvent evt)
    {
        public ManagedSession Session { get; } = session;

        public ApprovalEvent Event { get; } = evt;

        public CancellationTokenSource Cancellation { get; } = CancellationTokenSource.CreateLinkedTokenSource(session.Lifetime.Token);

        public bool Answered { get; set; }
    }

    /// <summary>
    /// <c>resolved</c> после таймаута: адаптер ставит только decision (deny), причину дописываем здесь —
    /// оболочка покажет «отказано по таймауту» на карточке.
    /// </summary>
    public ApprovalEvent Annotate(ApprovalEvent evt)
    {
        lock (_gate)
        {
            return evt.Status == ApprovalStatus.Resolved && evt.Reason is null && _timedOut.ContainsKey(evt.ApprovalId)
                ? evt with { Reason = ApprovalReason.Timeout }
                : evt;
        }
    }

    /// <summary>Насос видел событие апрува (оно уже ушло в транскрипт): pending → спросить оболочку; resolved → снять ожидание.</summary>
    public Task ObserveAsync(ManagedSession session, ApprovalEvent evt)
    {
        if (evt.Status == ApprovalStatus.Pending)
        {
            return session.IsToolAllowed(evt.Tool) ? BeginAsync(session, evt, answered: true) : BeginAsync(session, evt, answered: false);
        }

        lock (_gate)
        {
            if (_pending.Remove(evt.ApprovalId, out var pending) && !pending.Answered)
            {
                // харнес закрыл апрув сам (interrupt, конец хода) — оболочке больше нечего отвечать
                pending.Cancellation.Cancel();
            }
        }

        return Task.CompletedTask;
    }

    /// <summary><c>approval/respond</c>: решение оболочки; ошибка — если апрув уже не ждёт (просрочен / прерван / отвечен).</summary>
    public void Resolve(string approvalId, ApprovalDecision decision)
    {
        lock (_gate)
        {
            if (!_pending.TryGetValue(approvalId, out var pending))
            {
                throw _timedOut.ContainsKey(approvalId)
                    ? SessionErrors.ApprovalExpired(approvalId)
                    : SessionErrors.ApprovalNotFound(approvalId);
            }

            // false — таймаут или ошибка оболочки на подтверждение успели раньше: харнесу уже передано deny
            if (!outbound.ResolveApproval(approvalId, decision))
            {
                throw SessionErrors.ApprovalExpired(approvalId);
            }

            pending.Answered = true;
            if (decision is ApprovalDecision.AllowForSession or ApprovalDecision.AllowAlways)
            {
                pending.Session.AllowTool(pending.Event.Tool);
            }
        }
    }

    /// <summary>Сессия закончилась или закрыта: снять всё, что ждало решения, и забыть её просроченные апрувы.</summary>
    public void Forget(ManagedSession session)
    {
        lock (_gate)
        {
            foreach (var (id, pending) in _pending.Where(p => p.Value.Session == session).ToArray())
            {
                pending.Cancellation.Cancel();
                _pending.Remove(id);
            }

            foreach (var id in _timedOut.Where(p => p.Value == session).Select(p => p.Key).ToArray())
            {
                _timedOut.Remove(id);
            }
        }
    }

    private Task BeginAsync(ManagedSession session, ApprovalEvent evt, bool answered)
    {
        Pending pending;
        lock (_gate)
        {
            pending = new Pending(session, evt) { Answered = answered };
            _pending[evt.ApprovalId] = pending;
        }

        // фон: насос событий не ждёт решения человека (до 5 минут) — иначе transcript встаёт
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
    private Task AutoAllowAsync(Pending pending) => AnswerAsync(pending, ApprovalDecision.AllowForSession);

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

    /// <summary>Ждёт ли чего-то ещё этот апрув (для тестов и диагностики).</summary>
    public bool IsPending(string approvalId)
    {
        lock (_gate)
        {
            return _pending.ContainsKey(approvalId);
        }
    }
}
