using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Методы <c>session/*</c> (раздел 3): сессия живёт, пока идёт канал; события каждой — <see cref="SupervisorClient.SessionEventReceived"/>
/// (фильтр по sessionId — <see cref="SupervisorClient.SubscribeSessionEvents"/>). Ответ <c>{}</c> возвращается как Task.
/// </summary>
public sealed class SessionsApi(RpcConnection connection)
{
    /// <summary>Спека запуска = ряд чипов композера. Отвечается после init-сообщения харнеса (модель и права уже известны).</summary>
    public Task<SessionStartResult> StartAsync(SessionStartParams spec, CancellationToken ct = default) =>
        connection.CallAsync<SessionStartResult>(Methods.SessionStart, spec.ToJson(), ct);

    /// <summary>Один вызов — один ход; конец хода виден событием <c>turnEnd</c>. Ошибки: SESSION_NOT_FOUND, SESSION_BUSY, PROCESS_DIED.</summary>
    public Task SendMessageAsync(string sessionId, string text, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.SessionSendMessage, new SessionSendMessageParams(sessionId, text).ToJson(), ct);

    /// <summary>Эффект — <c>turnEnd</c> со <c>stopReason: "interrupted"</c>; без cap <c>interrupt</c> — NOT_SUPPORTED.</summary>
    public Task InterruptAsync(string sessionId, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.SessionInterrupt, new SessionInterruptParams(sessionId).ToJson(), ct);

    public Task<SessionListResult> ListAsync(CancellationToken ct = default) =>
        connection.CallAsync<SessionListResult>(Methods.SessionList, ct);

    /// <summary>Kill-tree; события <c>processState</c> и <c>sessionEnd</c> уходят до ответа.</summary>
    public Task CloseAsync(string sessionId, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.SessionClose, new SessionCloseParams(sessionId).ToJson(), ct);
}
