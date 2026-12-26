using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Storage;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Насос событий одной сессии (задача 8): читает поток адаптера по порядку <c>seq</c>, применяет каждое событие
/// к фазе и здоровью процесса и — после публикации сессии — записывает в хранилище (R0.5: наша база — источник
/// правды о транскрипте) и отдаёт в канал уведомлением <c>session/event</c>, обрабатывает апрувы через брокер.
/// До публикации (init ещё не пришёл) события копятся в канале адаптера: провал старта — они не уходят, оболочка
/// не слышит о сессии, которую не узнала. Чтение потока и записи в канал — без токена жизни: поток кончается сам
/// после <c>sessionEnd</c>, а последние события должны дойти до оболочки. Ничего не блокирует: запрос апрува ждёт
/// решения в фоновой задаче брокера. Ошибка хранилища не рвёт насос — живая сессия важнее истории.
/// </summary>
public static class SessionPump
{
    public static async Task RunAsync(ManagedSession session, ApprovalBroker broker, OutboundCalls outbound, ISessionStore store)
    {
        var forward = true;
        try
        {
            await foreach (var raw in session.Run.Events)
            {
                // resolved после таймаута получает reason timeout — и в состояние, и в канал
                var evt = raw is ApprovalEvent approval ? broker.Annotate(approval) : raw;
                session.Apply(evt);
                // стикер «Задачи» (features 3.4): состояние считается всегда, в базу и в канал — после публикации
                var tasksChanged = session.Tasks.Apply(evt);
                if (!forward)
                {
                    continue;
                }

                if (!session.IsPublished)
                {
                    try
                    {
                        await session.Published.Task;
                    }
                    catch (OperationCanceledException)
                    {
                        forward = false; // старт провалился: дальнейшие события только в состояние (stderrTail для ошибки)
                        continue;
                    }
                }

                Persist(store, session, evt);
                if (tasksChanged)
                {
                    session.PersistTasks(store);
                }

                await outbound.NotifySessionEventAsync(evt, CancellationToken.None);
                if (tasksChanged)
                {
                    await outbound.NotifyTasksChangedAsync(new SessionTasksChangedNotification(session.SessionId), CancellationToken.None);
                }
                if (evt is ApprovalEvent approvalEvent)
                {
                    await broker.ObserveAsync(session, approvalEvent);
                }

                if (evt is SessionEndEvent)
                {
                    broker.Forget(session);
                }
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // канал сломан (оболочка ушла) или адаптер упал: сессия остаётся с последним известным состоянием
        }
        finally
        {
            await session.Adapter.DisposeAsync(); // процесс умер сам — освободить его дескрипторы; при close это уже сделано
        }
    }

    /// <summary>Событие в базу вместе с состоянием строки и временем; код выхода — с <c>processState exited</c>, причина — с <c>sessionEnd</c>.</summary>
    private static void Persist(ISessionStore store, ManagedSession session, SessionEvent evt)
    {
        try
        {
            store.Append(session.SessionId, evt, session.State, evt is ProcessStateEvent { State: ProcessState.Exited } exited ? exited.ExitCode : null);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // диск полон или база заперта: сессия продолжает идти в канале, история обрывается на этом событии
        }
    }
}
