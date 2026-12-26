using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Sessions;

/// <summary>Методы сессии после старта: прерывание, закрытие, ответ на апрув; конец работы супервизора. Сообщение — SessionManager.Send.cs.</summary>
public sealed partial class SessionManager
{
    /// <summary>Прервать ход; эффекта нет, если ход не идёт. Без cap <c>interrupt</c> → <c>NOT_SUPPORTED</c>.
    /// R0.4: реплики из очереди отправки (харнес их ещё не получил) возвращаются человеку уведомлениями
    /// <c>session/userMessageReturned</c> — до interrupt, одно на реплику; затем прерывается сам ход, если идёт.</summary>
    public async Task<EmptyResult> InterruptAsync(SessionInterruptParams parms, CancellationToken ct)
    {
        var session = Find(parms.SessionId);
        if (!session.Adapter.Capabilities.Interrupt)
        {
            throw SessionErrors.NotSupported("interrupt");
        }

        if (session.IsExited)
        {
            throw Died(session);
        }

        foreach (var (input, _) in session.ReturnPending())
        {
            await outbound.NotifyUserMessageReturnedAsync(
                new UserMessageReturnedNotification(session.SessionId, input.Text, AttachmentInfo.FromAll(input.Attachments)), ct);
        }

        if (session.CanInterrupt())
        {
            await session.Adapter.InterruptAsync(ct);
        }

        return new EmptyResult();
    }

    /// <summary>Kill-tree; события <c>processState</c> и <c>sessionEnd</c> уходят в канал до ответа, после которого сессии в списке нет.</summary>
    public async Task<EmptyResult> CloseAsync(SessionCloseParams parms, CancellationToken ct)
    {
        ManagedSession session;
        lock (_gate)
        {
            session = Find(parms.SessionId);
            _sessions.Remove(session.SessionId);
        }

        await TearDownAsync(session);
        return new EmptyResult();
    }

    /// <summary><c>approval/respond</c>: решение передаётся ожидающему запросу; ошибка — если апрув уже закрыт.
    /// Работа синхронная, но ошибка уходит в задачу, а не бросается на вызове — как у остальных методов.</summary>
    public Task<EmptyResult> ResolveApprovalAsync(ApprovalRespondParams parms, CancellationToken ct)
    {
        try
        {
            SessionErrors.Require(parms.ApprovalId, "approvalId");
            Broker.Resolve(parms.ApprovalId, parms.Decision);
            return Task.FromResult(new EmptyResult());
        }
        catch (RpcException e)
        {
            return Task.FromException<EmptyResult>(e);
        }
    }

    /// <summary>Конец работы супервизора: убить все сессии (kill-tree адаптера; Job Object — за горизонтом).</summary>
    public async ValueTask DisposeAsync()
    {
        ManagedSession[] sessions;
        lock (_gate)
        {
            sessions = _sessions.Values.ToArray();
            _sessions.Clear();
        }

        foreach (var session in sessions)
        {
            await TearDownAsync(session);
        }
    }

    /// <summary>Закрыть сессию: снять апрувы, остановить подписку на процессы, убить дерево, дождаться насоса — последние события уже в канале.</summary>
    private async Task TearDownAsync(ManagedSession session)
    {
        StopWatch(session.SessionId);
        try
        {
            await session.DisposeAsync();
            if (session.Pump is { } pump)
            {
                await pump;
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // процесс не убился или канал сломан — сессию всё равно забываем
        }

        Broker.Forget(session);
    }
}
