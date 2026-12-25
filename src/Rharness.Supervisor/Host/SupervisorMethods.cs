using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Env;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Реестр методов супервизора по docs/protocol.md (раздел 3): <c>accounts/*</c> — <see cref="AccountsMethods"/>,
/// <c>harnesses/*</c> — <see cref="HarnessesMethods"/>, <c>env/detect</c> — <see cref="EnvironmentDetector"/>,
/// <c>session/*</c> и <c>approval/respond</c> — блок Sessions (список, история и имя читают хранилище — R0.5).
/// Зависимости приходят параметрами: composition root собирает блоки, реестр только связывает имена с обработчиками.
/// </summary>
public static class SupervisorMethods
{
    /// <summary>Роутер со всеми методами сборки 1; <paramref name="onInitialized"/> получает clientInfo оболочки для лога.</summary>
    public static MethodRouter CreateRouter(
        SessionManager sessions,
        AccountsMethods accounts,
        HarnessesMethods harnesses,
        EnvironmentDetector detector,
        Action<ClientInfo?>? onInitialized = null,
        ProjectMethods? projects = null)
    {
        var router = new MethodRouter(SupervisorInfo.Handshake(), onInitialized);

        // accounts/* — блок Accounts + кэш статусов; именованные аккаунты по ключу и база харнеса — R0.8a
        router.Register<AccountsDetectParams, AccountsResult>(Methods.AccountsDetect, accounts.DetectAsync);
        router.Register<AccountsListParams, AccountsResult>(Methods.AccountsList, accounts.ListAsync);
        router.Register<AccountsValidateParams, AccountsValidateResult>(Methods.AccountsValidate, accounts.ValidateAsync);
        router.Register<AccountsLoginParams, AccountsLoginResult>(Methods.AccountsLogin, accounts.LoginAsync);
        router.Register<AccountsCreateParams, AccountResult>(Methods.AccountsCreate, accounts.CreateAsync);
        router.Register<AccountsUpdateParams, AccountResult>(Methods.AccountsUpdate, accounts.UpdateAsync);
        router.Register<AccountsDeleteParams, EmptyResult>(Methods.AccountsDelete, accounts.DeleteAsync);
        router.Register<AccountsModelsParams, AccountsModelsResult>(Methods.AccountsModels, accounts.ModelsAsync);

        // defaults/* — база харнеса (аккаунт и модель для session/start без явных полей)
        router.Register<DefaultsGetParams, HarnessDefault>(Methods.DefaultsGet, accounts.GetDefaultsAsync);
        router.Register<DefaultsSetParams, HarnessDefault>(Methods.DefaultsSet, accounts.SetDefaultsAsync);

        // harnesses/* — блок Harnesses; прогресс установки — уведомления из ChannelProgress
        router.Register<EmptyResult, HarnessesCatalogResult>(Methods.HarnessesCatalog, harnesses.CatalogAsync);
        router.Register<EmptyResult, HarnessesStatusResult>(Methods.HarnessesStatus, harnesses.StatusAsync);
        router.Register<HarnessesInstallParams, HarnessesInstallResult>(Methods.HarnessesInstall, harnesses.InstallAsync);

        // env/* — блок Environment: все инструменты каталога по порядку
        router.Register<EmptyResult, EnvDetectResult>(Methods.EnvDetect, async (_, ct) =>
            new EnvDetectResult((await detector.DetectAsync(ct)).Select(ToEnvTool).ToArray()));

        // session/* — блок Sessions; список включает закрытые из хранилища, история и имя — тоже оттуда (R0.5);
        // архив — R0.3: по умолчанию скрыт, с includeArchived — в списке с archived: true
        router.Register<SessionStartParams, SessionStartResult>(Methods.SessionStart, (parms, ct) => sessions.StartAsync(parms, ct));
        router.Register<SessionSendMessageParams, EmptyResult>(Methods.SessionSendMessage, sessions.SendMessageAsync);
        router.Register<SessionInterruptParams, EmptyResult>(Methods.SessionInterrupt, sessions.InterruptAsync);
        router.Register<SessionListParams, SessionListResult>(Methods.SessionList, parms => ToList(sessions, parms.IncludeArchived));
        router.Register<SessionCloseParams, EmptyResult>(Methods.SessionClose, sessions.CloseAsync);
        router.Register<SessionHistoryParams, SessionHistoryResult>(Methods.SessionHistory, sessions.HistoryAsync);
        router.Register<SessionRenameParams, EmptyResult>(Methods.SessionRename, sessions.RenameAsync);
        router.Register<SessionArchiveParams, EmptyResult>(Methods.SessionArchive, sessions.ArchiveAsync);

        // project/* — проекты сайдбара (R0.3): та же база, что у сессий; проверка папки — файловая система блока Sessions
        projects ??= new ProjectMethods(sessions.Projects, sessions.FileSystem);
        router.Register<EmptyResult, ProjectListResult>(Methods.ProjectList, projects.ListAsync);
        router.Register<ProjectCreateParams, ProjectInfo>(Methods.ProjectCreate, projects.CreateAsync);
        router.Register<ProjectRenameParams, EmptyResult>(Methods.ProjectRename, projects.RenameAsync);
        router.Register<ProjectRemoveParams, EmptyResult>(Methods.ProjectRemove, projects.RemoveAsync);

        // approval/respond — низкоуровневая регистрация: обязательность decision проверяем сами
        router.Register(Methods.ApprovalRespond, (request, ct) => RespondAsync(sessions, request, ct));

        return router;
    }

    private static EnvTool ToEnvTool(ToolInfo tool) =>
        new(tool.Name, tool.Found, tool.Version, tool.Path, tool.Purpose, tool.InstallHint);

    private static SessionListResult ToList(SessionManager sessions, bool includeArchived) =>
        new(sessions.List(includeArchived).Select(s => s.ToInfo()).ToArray());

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
