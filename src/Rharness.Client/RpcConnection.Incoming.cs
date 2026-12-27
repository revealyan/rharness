using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Входящие от супервизора (разделы 1, 5 протокола): запрос <c>approval/request</c> → подтверждение <c>result: null</c>
/// и событие <see cref="ApprovalRequested"/>; запрос неизвестного метода → -32601; уведомления → типизированные события,
/// неизвестные и событие с незнакомым kind — <see cref="UnknownNotification"/> сырьём (минорные расширения не рвут канал).
/// </summary>
public sealed partial class RpcConnection
{
    /// <summary>Событие <c>session/event</c> (union по kind) — общий поток всех сессий.</summary>
    public event Action<SessionEvent>? SessionEventReceived;

    /// <summary>Прогресс установки <c>harnesses/installProgress</c> — идёт, пока выполняется <c>harnesses/install</c>.</summary>
    public event Action<InstallProgressNotification>? InstallProgress;

    /// <summary>Родной логин закончился: <c>accounts/loginFinished</c>.</summary>
    public event Action<LoginFinishedNotification>? LoginFinished;

    /// <summary>Уведомление <c>files/changed</c> (раздел 11): что поменялось в следимом проекте с прошлого уведомления.</summary>
    public event Action<FilesChangedNotification>? FilesChanged;
    /// <summary>R0.6: задачи стикера сессии изменились — список забирается <c>session/tasks</c>.</summary>
    public event Action<SessionTasksChangedNotification>? TasksChanged;

    /// <summary>R0.6: очередной снимок процессов и портов по подписке <c>process/watch</c>.</summary>
    public event Action<ProcessSnapshotNotification>? ProcessSnapshot;

    /// <summary>Уведомление <c>accounts/usageChanged</c> (R0.8c): фоновый опрос обновил лимиты аккаунта.</summary>
    public event Action<AccountsUsageChangedNotification>? UsageChanged;
    /// <summary>R0.4: реплика из очереди супервизора вернулась (Esc до того, как харнес её получил) — текст и вложения назад в инпут.</summary>
    public event Action<UserMessageReturnedNotification>? UserMessageReturned;

    /// <summary>R0.5c: имя сессии поменял супервизор — фоновый микрозапрос после первого хода (<c>ai</c>) или <c>session/rename</c> (<c>manual</c>).</summary>
    public event Action<SessionRenamedNotification>? SessionRenamed;

    /// <summary>Уведомление, которого клиент не знает, или событие с незнакомым kind — сырьём.</summary>
    public event Action<RpcMessage>? UnknownNotification;

    /// <summary>Супервизор спросил прав (раздел 5). Решение — <see cref="RespondApprovalAsync"/>, а не результат запроса.</summary>
    public event Action<ApprovalRequestParams>? ApprovalRequested;

    private async Task OnRequestAsync(long id, RpcMessage request, CancellationToken ct)
    {
        if (request.Method != Methods.ApprovalRequest)
        {
            await WriteSafeAsync(RpcMessage.Failure(id, RpcError.MethodNotFound(request.Method)), ct).ConfigureAwait(false);
            return;
        }

        var parms = Read<ApprovalRequestParams>(request);
        if (ApprovalRequested is null)
        {
            // карточку показать некому — честная ошибка: супервизор не ждёт таймаут, а сразу отдаёт харнесу deny
            var error = new RpcError((int)RpcErrorCode.InternalServerError, "No approval handler", null);
            await WriteSafeAsync(RpcMessage.Failure(id, error), ct).ConfigureAwait(false);
            return;
        }

        // подтверждение «карточка показана» — сразу; решение придёт отдельным approval/respond
        await WriteSafeAsync(RpcMessage.Success(id, RpcMessage.NullValue), ct).ConfigureAwait(false);
        Raise(ApprovalRequested, parms);
    }

    private void OnNotification(RpcMessage notification)
    {
        try
        {
            switch (notification.Method)
            {
                case Methods.SessionEvent:
                    Raise(SessionEventReceived, Read<SessionEvent>(notification));
                    break;
                case Methods.HarnessesInstallProgress:
                    Raise(InstallProgress, Read<InstallProgressNotification>(notification));
                    break;
                case Methods.AccountsLoginFinished:
                    Raise(LoginFinished, Read<LoginFinishedNotification>(notification));
                    break;
                case Methods.FilesChanged:
                    Raise(FilesChanged, Read<FilesChangedNotification>(notification));
                    break;
                case Methods.AccountsUsageChanged:
                    Raise(UsageChanged, Read<AccountsUsageChangedNotification>(notification));
                    break;
                case Methods.SessionTasksChanged:
                    Raise(TasksChanged, Read<SessionTasksChangedNotification>(notification));
                    break;
                case Methods.ProcessSnapshot:
                    Raise(ProcessSnapshot, Read<ProcessSnapshotNotification>(notification));
                    break;
                case Methods.SessionUserMessageReturned:
                    Raise(UserMessageReturned, Read<UserMessageReturnedNotification>(notification));
                    break;
                case Methods.SessionRenamed:
                    Raise(SessionRenamed, Read<SessionRenamedNotification>(notification));
                    break;
                default:
                    Raise(UnknownNotification, notification);
                    break;
            }
        }
        catch (JsonException)
        {
            // незнакомый kind события — минорное расширение протокола
            Raise(UnknownNotification, notification);
        }
    }

    private async Task WriteSafeAsync(RpcMessage message, CancellationToken ct)
    {
        try
        {
            await Transport.WriteAsync(RpcFraming.Encode(message), ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Raise(HandlerFailed, e);
        }
    }

    private static T Read<T>(RpcMessage message) =>
        JsonSerializer.Deserialize(message.Params ?? RpcMessage.EmptyObject, RpcCalls.TypeInfo<T>())!;
}
