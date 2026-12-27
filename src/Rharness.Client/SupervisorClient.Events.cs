using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// События канала — прямая трансляция с <see cref="RpcConnection"/>, поднимаются в потоке его цикла чтения:
/// порядок (и seq событий одной сессии) сохраняется, обработчики не должны блокировать надолго — оболочка
/// перебрасывает в свой UI-поток сама. Исключение обработчика не рвёт канал — уходит в <see cref="HandlerFailed"/>.
/// </summary>
public sealed partial class SupervisorClient
{
    /// <summary>Событие <c>session/event</c> — общий поток всех сессий; фильтр по сессии — <see cref="SubscribeSessionEvents"/>.</summary>
    public event Action<SessionEvent>? SessionEventReceived
    {
        add => _connection.SessionEventReceived += value;
        remove => _connection.SessionEventReceived -= value;
    }

    /// <summary>Прогресс установки <c>harnesses/installProgress</c> (все харнесы; для одного — <c>IProgress</c> в <c>InstallAsync</c>).</summary>
    public event Action<InstallProgressNotification>? InstallProgress
    {
        add => _connection.InstallProgress += value;
        remove => _connection.InstallProgress -= value;
    }

    /// <summary>Родной логин закончился: <c>accounts/loginFinished</c> (loggedIn / cancelled / failed).</summary>
    public event Action<LoginFinishedNotification>? LoginFinished
    {
        add => _connection.LoginFinished += value;
        remove => _connection.LoginFinished -= value;
    }

    /// <summary>R0.6: задачи стикера сессии изменились (<c>session/tasksChanged</c>) — за списком в <see cref="Tasks"/> (<c>TasksAsync</c>).</summary>
    public event Action<SessionTasksChangedNotification>? TasksChanged
    {
        add => _connection.TasksChanged += value;
        remove => _connection.TasksChanged -= value;
    }

    /// <summary>R0.6: снимок процессов и портов по подписке <see cref="Processes"/>.<c>WatchAsync</c> (<c>process/snapshot</c>).</summary>
    public event Action<ProcessSnapshotNotification>? ProcessSnapshot
    {
        add => _connection.ProcessSnapshot += value;
        remove => _connection.ProcessSnapshot -= value;
    }

    /// <summary>
    /// R0.4 (features 1.18, ответ владельца 6): реплика, отправленная во время хода и не ушедшая харнесу, вернулась по Esc
    /// (<c>session/userMessageReturned</c>) — по одному уведомлению на реплику, по порядку постановки. Оболочка возвращает текст
    /// и чипы вложений в инпут; в транскрипте реплики не было (она ждёт эха <c>userMessage</c>).
    /// </summary>
    public event Action<UserMessageReturnedNotification>? UserMessageReturned
    {
        add => _connection.UserMessageReturned += value;
        remove => _connection.UserMessageReturned -= value;
    }

    /// <summary>
    /// R0.5c (features 2.7): супервизор переименовал сессию (<c>session/renamed</c>) — имя придумала модель после первого хода
    /// (<c>source: "ai"</c>) или человек через <c>session/rename</c> (<c>"manual"</c>; приходит и тому, кто звал метод — второй клиент,
    /// remote control). Не событие <c>session/event</c>: вне транскрипта. Строку сайдбара и открытую сессию обновляют по нему.
    /// </summary>
    public event Action<SessionRenamedNotification>? SessionRenamed
    {
        add => _connection.SessionRenamed += value;
        remove => _connection.SessionRenamed -= value;
    }

    /// <summary>Супервизор спросил прав (<c>approval/request</c>): показать карточку; решение — <see cref="ApprovalApi.RespondAsync"/>.</summary>
    public event Action<ApprovalRequestParams>? ApprovalRequested
    {
        add => _connection.ApprovalRequested += value;
        remove => _connection.ApprovalRequested -= value;
    }

    /// <summary>Уведомление <c>files/changed</c> (R0.7): что поменялось в следимых проектах — то же, что <see cref="FilesApi.Changed"/>.</summary>
    public event Action<FilesChangedNotification>? FilesChanged
    {
        add => _connection.FilesChanged += value;
        remove => _connection.FilesChanged -= value;
    }

    /// <summary>Уведомление <c>accounts/usageChanged</c> (R0.8c): лимиты аккаунта обновились фоновым опросом — то же, что <see cref="AccountsApi.UsageChanged"/>.</summary>
    public event Action<AccountsUsageChangedNotification>? UsageChanged
    {
        add => _connection.UsageChanged += value;
        remove => _connection.UsageChanged -= value;
    }

    /// <summary>Уведомление, которого клиент не знает — сырьём.</summary>
    public event Action<RpcMessage>? UnknownNotification
    {
        add => _connection.UnknownNotification += value;
        remove => _connection.UnknownNotification -= value;
    }

    /// <summary>Исключение в обработчике события или сбой I/O канала — в лог оболочки.</summary>
    public event Action<Exception>? HandlerFailed
    {
        add => _connection.HandlerFailed += value;
        remove => _connection.HandlerFailed -= value;
    }

    /// <summary>Строка канала, которая не разбирается как сообщение — в лог.</summary>
    public event Action<string>? InvalidFrame
    {
        add => _connection.InvalidFrame += value;
        remove => _connection.InvalidFrame -= value;
    }
}
