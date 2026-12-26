using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Sessions;

/// <summary>Методы сессии после старта: сообщение, прерывание, закрытие, ответ на апрув; конец работы супервизора.</summary>
public sealed partial class SessionManager
{
    /// <summary>Одно сообщение — один ход; ход уже идёт → <c>SESSION_BUSY</c> (очередь промптов — не в сборке 1).
    /// Сессия без имени (стартовала без промпта) получает его из первого сообщения — в памяти и в хранилище.</summary>
    public async Task<EmptyResult> SendMessageAsync(SessionSendMessageParams parms, CancellationToken ct)
    {
        var session = Find(parms.SessionId);
        SessionErrors.Require(parms.Text, "text");
        if (session.Title is null && SessionTitles.FromPrompt(parms.Text) is { } title)
        {
            session.Title = title;
            store.SetTitle(session.SessionId, title);
        }

        switch (session.EnterTurn())
        {
            case SessionAccess.Died:
                throw Died(session);
            case SessionAccess.Busy:
                throw SessionErrors.SessionBusy(session.SessionId);
        }

        // реплика человека — в транскрипт (база + канал) перед первым событием хода; не ушло в харнес — снимается
        var ticket = session.EnqueueUserMessage(parms.Text, DateTime.UtcNow);
        try
        {
            await session.Adapter.SendMessageAsync(parms.Text, ct);
        }
        catch
        {
            session.TurnAborted();
            session.WithdrawUserMessage(ticket);
            throw;
        }

        return new EmptyResult();
    }

    /// <summary>Прервать ход; эффекта нет, если ход не идёт. Без cap <c>interrupt</c> → <c>NOT_SUPPORTED</c>.</summary>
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
