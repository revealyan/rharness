using Rharness.Protocol;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Реестр методов супервизора по docs/protocol.md (раздел 3) — место для обработчиков задач 3–8.
/// В задаче 2 всё, кроме <c>initialize</c> (он в самом роутере), — заглушки: методы-списки отвечают пустым результатом
/// правильного типа, остальные — -32014 NOT_SUPPORTED. Реальная логика заменяет строку регистрации, схему — нет.
/// </summary>
public static class SupervisorMethods
{
    /// <summary>Роутер со всеми методами сборки 1; <paramref name="onInitialized"/> получает clientInfo оболочки для лога.</summary>
    public static MethodRouter CreateRouter(Action<ClientInfo?>? onInitialized = null)
    {
        var router = new MethodRouter(SupervisorInfo.Handshake(), onInitialized);

        // accounts/* — задача 6: список пуст, пока не вызван detect
        router.Register<AccountsListParams, AccountsResult>(Methods.AccountsList, _ => new AccountsResult([]));
        router.RegisterNotSupported(Methods.AccountsDetect);
        router.RegisterNotSupported(Methods.AccountsValidate);
        router.RegisterNotSupported(Methods.AccountsLogin);

        // harnesses/* — задача 5: каталог и статус пустые, установки нет
        router.Register<EmptyResult, HarnessesCatalogResult>(Methods.HarnessesCatalog, _ => new HarnessesCatalogResult([]));
        router.RegisterNotSupported(Methods.HarnessesInstall);
        router.Register<EmptyResult, HarnessesStatusResult>(Methods.HarnessesStatus, _ => new HarnessesStatusResult([]));

        // env/* — задача 7
        router.Register<EmptyResult, EnvDetectResult>(Methods.EnvDetect, _ => new EnvDetectResult([]));

        // session/* — задача 8
        router.RegisterNotSupported(Methods.SessionStart);
        router.RegisterNotSupported(Methods.SessionSendMessage);
        router.RegisterNotSupported(Methods.SessionInterrupt);
        router.Register<EmptyResult, SessionListResult>(Methods.SessionList, _ => new SessionListResult([]));
        router.RegisterNotSupported(Methods.SessionClose);

        // approval/* — задача 8 (ApprovalBroker): решение по апруву придёт через OutboundCalls.ResolveApproval
        router.RegisterNotSupported(Methods.ApprovalRespond);

        return router;
    }
}
