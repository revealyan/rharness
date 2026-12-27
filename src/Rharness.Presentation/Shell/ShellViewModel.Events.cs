using Rharness.Presentation.Notifications;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Shell;

/// <summary>
/// События канала → сайдбар: live-статусы строк (features 4.4, 4.8) и активная сессия. Вызывается в потоке UI
/// (App перебросил). Статус строки: текст/инструменты — работает; апрув pending — ждёт; turnEnd — готово;
/// processState exited / sessionEnd — умерла; закрытую (<c>closed</c>) — «закрыта»: вид убираем, строка остаётся
/// в списке (R0.5: закрытые переживают перезапуск, их можно продолжить).
/// </summary>
public sealed partial class ShellViewModel
{
    public void OnSessionEvent(SessionEvent e)
    {
        var item = ItemFor(e.SessionId);
        item.LastEventAt = e.At;
        switch (e)
        {
            case ApprovalEvent approval:
                item.State = approval.Status == ApprovalStatus.Pending
                    ? SessionState.Waiting
                    : item.State == SessionState.Waiting ? SessionState.Running : item.State;
                break;
            case TurnEndEvent:
                item.State = SessionState.Idle;
                break;
            case ProcessStateEvent process when process.State == ProcessState.Exited:
                item.State = SessionState.Exited;
                break;
            case ErrorEvent error when !error.Recoverable:
                item.State = SessionState.Exited;
                break;
            case TextDeltaEvent or ThinkingDeltaEvent or ToolStartEvent or ToolEndEvent or FileEditEvent or CommandEvent:
                if (item.State != SessionState.Waiting)
                {
                    item.State = SessionState.Running;
                }

                break;
        }

        if (_opened.TryGetValue(e.SessionId, out var session))
        {
            session.Handle(e);
        }

        if (e is SessionEndEvent end)
        {
            item.State = SessionState.Exited;
            item.EndReason = end.Reason;
            if (end.Reason == SessionEndReason.Closed)
            {
                RemoveOpened(e.SessionId);
            }
        }

        Touch();
    }

    /// <summary><c>approval/request</c> (раздел 5): у открытой сессии карточка уже показана (или будет создана здесь); строка — «ждёт».</summary>
    public void OnApprovalRequested(ApprovalRequestParams request)
    {
        if (_opened.TryGetValue(request.SessionId, out var session))
        {
            session.EnsureApproval(request);
        }

        ItemFor(request.SessionId).State = SessionState.Waiting;
        Touch();
    }

    private void OnIdentityChanged(SessionViewModel session)
    {
        if (_owned.TryGetValue(session, out var previous))
        {
            Remove(previous.SessionId); // перезапуск: id сменился — строка пересоздаётся
        }

        foreach (var stale in _opened.Where(pair => ReferenceEquals(pair.Value, session)).Select(pair => pair.Key).ToList())
        {
            _opened.Remove(stale); // событий со старым id больше не будет
        }

        _opened[session.SessionId!] = session; // события канала идут в открытую сессию
        var item = ItemFor(session.SessionId!, session.Harness, session.AccountId, session.ProjectPath);
        item.Title ??= session.Title;
        item.Model = session.Model;
        item.State = session.State;
        if (item.ParentId != session.ParentId)
        {
            item.ParentId = session.ParentId; // продолжение — дочка продолженной сессии (дерево сайдбара, R0.3)
            GroupOf(item)?.Rebuild();
        }

        _owned[session] = item;
        ActiveSession = session;
        Touch();
    }

    /// <summary>«Отмена» в режиме возобновления (R0.3): закрытая сессия снова только для чтения, а активной становится новая.</summary>
    private void OnResumeCancelled(SessionViewModel session)
    {
        if (ReferenceEquals(ActiveSession, session))
        {
            NewSession();
        }
    }

    private void OnSessionEnded(SessionViewModel session)
    {
        // строку обновило событие; открытая сессия остаётся доступной для «Перезапустить»
        _ = session;
    }

    /// <summary>Первое сообщение сессии из списка — имя строки сайдбара (у черновика строку создаст IdentityChanged).</summary>
    private void OnTitleChanged(SessionViewModel session)
    {
        if (session.SessionId is { } id && session.Title is { } title)
        {
            ItemFor(id).Title = title;
        }
    }

    /// <summary>
    /// R0.5c: <c>session/renamed</c> — супервизор назвал сессию (модель после первого хода, <c>source: ai</c>) или её переименовали
    /// в другом клиенте (<c>manual</c>): строка сайдбара — любой сессии, открытой — ещё и шапка (<see cref="SessionViewModel.OnRenamed"/>).
    /// </summary>
    public void OnSessionRenamed(SessionRenamedNotification notification)
    {
        ItemFor(notification.SessionId).Title = notification.Title;
        if (_opened.TryGetValue(notification.SessionId, out var session))
        {
            session.OnRenamed(notification);
        }

        Touch();
    }

    private void OnSessionDiscarded(SessionViewModel session)
    {
        Sessions.Remove(session);
        _owned.Remove(session);
        if (ReferenceEquals(ActiveSession, session))
        {
            ActiveSession = null;
        }
    }

    /// <summary>
    /// R0.4 (features 1.18): <c>session/userMessageReturned</c> — реплика открытой сессии вернулась по Esc; реплика не из
    /// окна (remote control) сессии не касается — Shell только маршрутизирует в открытую.
    /// </summary>
    public void OnUserMessageReturned(UserMessageReturnedNotification notification)
    {
        if (_opened.TryGetValue(notification.SessionId, out var session))
        {
            session.OnUserMessageReturned(notification);
        }
    }

    private void OnMessageReturned(SessionViewModel session) => Notification?.Invoke(ToastTexts.MessageReturned);

    private void RemoveOpened(string sessionId)
    {
        if (_opened.Remove(sessionId, out var session))
        {
            OnSessionDiscarded(session);
        }
    }
}
