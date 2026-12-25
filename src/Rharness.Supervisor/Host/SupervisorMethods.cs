using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Реестр методов супервизора по docs/protocol.md (раздел 3). <c>session/*</c> и <c>approval/respond</c> — блок
/// Sessions (задача 8); <c>accounts/*</c>, <c>harnesses/*</c>, <c>env/*</c> — заглушки до своих задач: методы-списки
/// отвечают пустым результатом правильного типа, остальные — -32014 NOT_SUPPORTED. Реальная логика заменяет
/// строку регистрации, схему — нет.
/// </summary>
public static class SupervisorMethods
{
    /// <summary>Роутер со всеми методами сборки 1; <paramref name="onInitialized"/> получает clientInfo оболочки для лога.</summary>
    public static MethodRouter CreateRouter(SessionManager sessions, Action<ClientInfo?>? onInitialized = null)
    {
        var router = new MethodRouter(SupervisorInfo.Handshake(), onInitialized);

        // accounts/* — следующая задача: список пуст, пока не вызван detect
        router.Register<AccountsListParams, AccountsResult>(Methods.AccountsList, _ => new AccountsResult([]));
        router.RegisterNotSupported(Methods.AccountsDetect);
        router.RegisterNotSupported(Methods.AccountsValidate);
        router.RegisterNotSupported(Methods.AccountsLogin);

        // harnesses/* — следующая задача: каталог и статус пустые, установки нет
        router.Register<EmptyResult, HarnessesCatalogResult>(Methods.HarnessesCatalog, _ => new HarnessesCatalogResult([]));
        router.RegisterNotSupported(Methods.HarnessesInstall);
        router.Register<EmptyResult, HarnessesStatusResult>(Methods.HarnessesStatus, _ => new HarnessesStatusResult([]));

        // env/* — следующая задача
        router.Register<EmptyResult, EnvDetectResult>(Methods.EnvDetect, _ => new EnvDetectResult([]));

        // session/* — блок Sessions
        router.Register<SessionStartParams, SessionStartResult>(Methods.SessionStart, (parms, ct) => sessions.StartAsync(parms, ct));
        router.Register<SessionSendMessageParams, EmptyResult>(Methods.SessionSendMessage, sessions.SendMessageAsync);
        router.Register<SessionInterruptParams, EmptyResult>(Methods.SessionInterrupt, sessions.InterruptAsync);
        router.Register<EmptyResult, SessionListResult>(Methods.SessionList, _ => ToList(sessions));
        router.Register<SessionCloseParams, EmptyResult>(Methods.SessionClose, sessions.CloseAsync);

        // approval/respond — низкоуровневая регистрация: обязательность decision проверяем сами
        router.Register(Methods.ApprovalRespond, (request, ct) => RespondAsync(sessions, request, ct));

        return router;
    }

    private static SessionListResult ToList(SessionManager sessions) =>
        new(sessions.List().Select(s => s.ToInfo()).ToArray());

    /// <summary>
    /// ? решение дочки: <c>decision</c> обязателен и должен быть строкой. STJ читает отсутствующий enum как
    /// <c>default</c> — то есть <c>allow</c>: пустой <c>approval/respond</c> автоматически разрешал бы инструмент.
    /// Поэтому params разбираем вручную, остальное — типизированным DTO.
    /// </summary>
    private static async Task<RpcMessage?> RespondAsync(SessionManager sessions, RpcMessage request, CancellationToken ct)
    {
        var parms = request.Params ?? RpcMessage.EmptyObject;
        if (parms.ValueKind != JsonValueKind.Object
            || !parms.TryGetProperty("decision", out var decision)
            || decision.ValueKind != JsonValueKind.String)
        {
            throw new RpcException(HostErrors.InvalidParams("decision", "missing"));
        }

        var respond = parms.Deserialize(ProtocolJson.Wire.ApprovalRespondParams)!;
        var result = await sessions.ResolveApprovalAsync(respond, ct);
        return RpcMessage.Success(request.Id.GetValueOrDefault(), JsonSerializer.SerializeToElement(result, ProtocolJson.Wire.EmptyResult));
    }
}
