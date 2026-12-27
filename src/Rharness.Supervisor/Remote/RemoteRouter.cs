using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Remote;

/// <summary>
/// Ограниченный роутер удалённого подключения (раздел 15): разрешены чтение, чат, апрувы и статус — <see cref="Allowed"/>;
/// <c>session/start</c> — только при <c>allowStart</c> включившего (<see cref="WithAllowStart"/>); всё остальное — METHOD_NOT_FOUND,
/// как будто метода нет (не раскрываем, что он существует). Разрешённые запросы идут в общий роутер супервизора — та же проверка
/// полей и те же ошибки, что у оболочки. <c>ping</c> отвечается здесь (оболочке он не нужен).
/// </summary>
public sealed class RemoteRouter(MethodRouter inner, Func<bool> allowStart)
{
    public const string Ping = "ping";

    /// <summary>Всегда: список, история, сообщение, прервать, ответ на апрув, задачи, статус супервизора.</summary>
    public static readonly string[] Allowed =
    [
        Ping, Methods.SessionList, Methods.SessionHistory, Methods.SessionSendMessage, Methods.SessionInterrupt,
        Methods.ApprovalRespond, Methods.SessionTasks, Methods.SupervisorStatus,
    ];

    /// <summary>Только при <c>allowStart</c>: старт сессий с телефона (спека — как у оболочки: проект, аккаунт, промпт).</summary>
    public static readonly string[] WithAllowStart = [Methods.SessionStart];

    public bool AllowStart => allowStart();

    public bool IsAllowed(string? method) =>
        method is not null && (Allowed.Contains(method, StringComparer.Ordinal) || AllowStart && WithAllowStart.Contains(method, StringComparer.Ordinal));

    public async Task<RpcMessage?> HandleAsync(RpcMessage request, CancellationToken ct)
    {
        if (request.Method == Ping)
        {
            return request.Id is { } pingId
                ? RpcMessage.Success(pingId, JsonSerializer.SerializeToElement(new RemotePingResult(DateTime.UtcNow), ProtocolJson.Wire.RemotePingResult))
                : null;
        }

        if (!IsAllowed(request.Method))
        {
            return request.Id is { } id ? RpcMessage.Failure(id, RpcError.MethodNotFound(request.Method)) : null;
        }

        return await inner.HandleAsync(request, ct).ConfigureAwait(false);
    }
}
