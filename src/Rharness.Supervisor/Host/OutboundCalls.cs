using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Rharness.Protocol;

namespace Rharness.Supervisor.Host;

/// <summary>Чем закончился запрос прав (docs/protocol.md, раздел 5).</summary>
/// <param name="Decision">Решение человека или deny.</param>
/// <param name="Reason">Таймаут — <see cref="ApprovalReason.Timeout"/>; после ответа человека — null.</param>
/// <param name="Error">Оболочка ответила на сам запрос <c>approval/request</c> ошибкой (карточку не показала) — её ошибка.</param>
public sealed record ApprovalOutcome(ApprovalDecision Decision, ApprovalReason? Reason = null, RpcError? Error = null)
{
    /// <summary>Истёк <c>timeoutMs</c> — харнесу передаётся deny.</summary>
    public static ApprovalOutcome TimedOut { get; } = new(ApprovalDecision.Deny, ApprovalReason.Timeout);
}

/// <summary>
/// Исходящие вызовы супервизора → оболочка (разделы 1, 5): запрос <c>approval/request</c> со своим id (ответ сопоставляется по нему),
/// уведомления <c>session/event</c>, <c>harnesses/installProgress</c>, <c>accounts/loginFinished</c>. Всё пишется через общий
/// <see cref="RpcWriter"/>. Ответы оболочки приходят из входящего потока — хост передаёт их в <see cref="HandleResponse"/>.
/// Решение по апруву идёт отдельным методом <c>approval/respond</c>: его обработчик (задача 8) зовёт <see cref="ResolveApproval"/>;
/// <c>result: null</c> на сам запрос — только подтверждение «карточка показана», ошибка на него — deny.
/// </summary>
public sealed class OutboundCalls(RpcWriter writer)
{
    private readonly object _gate = new();
    private readonly Dictionary<long, TaskCompletionSource<RpcMessage>> _requests = [];
    private readonly Dictionary<string, TaskCompletionSource<ApprovalOutcome>> _approvals = new(StringComparer.Ordinal);
    private long _nextId;

    /// <summary>Ответ оболочки на наш запрос; чужой id (повтор, опоздание) игнорируется — false.</summary>
    public bool HandleResponse(RpcMessage response)
    {
        lock (_gate)
        {
            if (response.Id is not { } id || !_requests.Remove(id, out var tcs))
            {
                return false;
            }

            tcs.TrySetResult(response);
            return true;
        }
    }

    /// <summary>
    /// Отправить <c>approval/request</c> и дождаться решения: <see cref="ResolveApproval"/>; таймаут <c>timeoutMs</c> → deny с reason
    /// timeout; ошибка оболочки на сам запрос → deny. Счётчик id — свой, независимый от счётчика оболочки (раздел 1).
    /// </summary>
    public async Task<ApprovalOutcome> RequestApprovalAsync(ApprovalRequestParams parms, CancellationToken ct)
    {
        var id = Interlocked.Increment(ref _nextId);
        var outcome = new TaskCompletionSource<ApprovalOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ack = new TaskCompletionSource<RpcMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            _approvals[parms.ApprovalId] = outcome;
            _requests[id] = ack;
        }

        // подтверждение «карточка показана»: ошибка на него = человек карточку не увидит → deny
        _ = ack.Task.ContinueWith(
            t =>
            {
                if (t.Result.Error is { } error)
                {
                    outcome.TrySetResult(new ApprovalOutcome(ApprovalDecision.Deny, Error: error));
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnRanToCompletion | TaskContinuationOptions.RunContinuationsAsynchronously,
            TaskScheduler.Default);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(parms.TimeoutMs);
        using var onCancel = timeout.Token.Register(() =>
        {
            if (ct.IsCancellationRequested)
            {
                outcome.TrySetCanceled(ct);
            }
            else
            {
                outcome.TrySetResult(ApprovalOutcome.TimedOut);
            }
        });

        try
        {
            var parmsElement = JsonSerializer.SerializeToElement(parms, ProtocolJson.Wire.ApprovalRequestParams);
            await writer.WriteAsync(RpcMessage.Request(id, Methods.ApprovalRequest, parmsElement), ct).ConfigureAwait(false);
            return await outcome.Task.ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                _approvals.Remove(parms.ApprovalId);
                _requests.Remove(id);
            }
        }
    }

    /// <summary>Решение по апруву — из обработчика <c>approval/respond</c>; false — такой апрув уже не ждёт (истёк, отвечен, прерван).</summary>
    public bool ResolveApproval(string approvalId, ApprovalDecision decision)
    {
        lock (_gate)
        {
            return _approvals.Remove(approvalId, out var tcs) && tcs.TrySetResult(new ApprovalOutcome(decision));
        }
    }

    public Task NotifySessionEventAsync(SessionEvent e, CancellationToken ct) =>
        NotifyAsync(Methods.SessionEvent, e, ProtocolJson.Wire.SessionEvent, ct);

    /// <summary>R0.4: реплика из очереди отправки вернулась человеку (Esc до того, как харнес её получил) — текст и вложения в инпут.</summary>
    public Task NotifyUserMessageReturnedAsync(UserMessageReturnedNotification n, CancellationToken ct) =>
        NotifyAsync(Methods.SessionUserMessageReturned, n, ProtocolJson.Wire.UserMessageReturnedNotification, ct);

    /// <summary>R0.6: задачи стикера изменились — оболочка идёт за ними в <c>session/tasks</c>.</summary>
    public Task NotifyTasksChangedAsync(SessionTasksChangedNotification n, CancellationToken ct) =>
        NotifyAsync(Methods.SessionTasksChanged, n, ProtocolJson.Wire.SessionTasksChangedNotification, ct);

    /// <summary>R0.5c: имя сессии поменял супервизор — модель придумала (<c>ai</c>) или человек через <c>session/rename</c> (<c>manual</c>).</summary>
    public Task NotifySessionRenamedAsync(SessionRenamedNotification n, CancellationToken ct) =>
        NotifyAsync(Methods.SessionRenamed, n, ProtocolJson.Wire.SessionRenamedNotification, ct);

    /// <summary>R0.6: очередной снимок процессов и портов по подписке <c>process/watch</c>.</summary>
    public Task NotifyProcessSnapshotAsync(ProcessSnapshotNotification n, CancellationToken ct) =>
        NotifyAsync(Methods.ProcessSnapshot, n, ProtocolJson.Wire.ProcessSnapshotNotification, ct);

    public Task NotifyInstallProgressAsync(InstallProgressNotification n, CancellationToken ct) =>
        NotifyAsync(Methods.HarnessesInstallProgress, n, ProtocolJson.Wire.InstallProgressNotification, ct);

    public Task NotifyLoginFinishedAsync(LoginFinishedNotification n, CancellationToken ct) =>
        NotifyAsync(Methods.AccountsLoginFinished, n, ProtocolJson.Wire.LoginFinishedNotification, ct);

    /// <summary>Изменения в файлах проекта (R0.7): <c>files/changed</c> — пока проект под <c>files/watch</c>.</summary>
    public Task NotifyFilesChangedAsync(FilesChangedNotification n, CancellationToken ct) =>
        NotifyAsync(Methods.FilesChanged, n, ProtocolJson.Wire.FilesChangedNotification, ct);

    /// <summary>Лимиты аккаунта обновились (R0.8c): <c>accounts/usageChanged</c> — фоновый опрос, пока у аккаунта есть живая сессия.</summary>
    public Task NotifyUsageChangedAsync(AccountsUsageChangedNotification n, CancellationToken ct) =>
        NotifyAsync(Methods.AccountsUsageChanged, n, ProtocolJson.Wire.AccountsUsageChangedNotification, ct);

    private Task NotifyAsync<T>(string method, T payload, JsonTypeInfo<T> typeInfo, CancellationToken ct) =>
        writer.WriteAsync(RpcMessage.Notification(method, JsonSerializer.SerializeToElement(payload, typeInfo)), ct);
}
