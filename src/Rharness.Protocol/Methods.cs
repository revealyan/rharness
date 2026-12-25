namespace Rharness.Protocol;

/// <summary>
/// Имена методов и уведомлений канала (docs/protocol.md, раздел 3). camelCase, как в спецификации:
/// метод — <c>ресурс/действие</c>. Инициатор запросов — раздел 1; уведомления (<c>*Finished</c>, <c>*Progress</c>, <c>session/event</c>) идут только от супервизора.
/// </summary>
public static class Methods
{
    public const string Initialize = "initialize";

    // accounts/* — аккаунты (учётные данные, которыми запускается харнес)
    public const string AccountsDetect = "accounts/detect";
    public const string AccountsList = "accounts/list";
    public const string AccountsValidate = "accounts/validate";
    public const string AccountsLogin = "accounts/login";
    public const string AccountsLoginFinished = "accounts/loginFinished";
    public const string AccountsCreate = "accounts/create";
    public const string AccountsUpdate = "accounts/update";
    public const string AccountsDelete = "accounts/delete";
    public const string AccountsModels = "accounts/models";

    // accounts/usage — лимиты подписки/плана (5 часов · неделя), R0.8c; обновление — уведомление accounts/usageChanged
    public const string AccountsUsage = "accounts/usage";
    public const string AccountsUsageChanged = "accounts/usageChanged";

    // defaults/* — «база» харнеса: аккаунт и модель для session/start без явных полей
    public const string DefaultsGet = "defaults/get";
    public const string DefaultsSet = "defaults/set";

    // harnesses/* — каталог и установка
    public const string HarnessesCatalog = "harnesses/catalog";
    public const string HarnessesInstall = "harnesses/install";
    public const string HarnessesStatus = "harnesses/status";
    public const string HarnessesInstallProgress = "harnesses/installProgress";

    // env/*
    public const string EnvDetect = "env/detect";

    // session/*
    public const string SessionStart = "session/start";
    public const string SessionSendMessage = "session/sendMessage";
    public const string SessionInterrupt = "session/interrupt";
    public const string SessionList = "session/list";
    public const string SessionClose = "session/close";
    public const string SessionHistory = "session/history";
    public const string SessionRename = "session/rename";
    public const string SessionEvent = "session/event";

    // approval/* — запрос прав (супервизор → оболочка) и ответ (оболочка → супервизор)
    public const string ApprovalRequest = "approval/request";
    public const string ApprovalRespond = "approval/respond";

    // supervisor/* — жизненный цикл супервизора (R0.8c): статус, корректный выход, перезапуск, хвост лога
    public const string SupervisorStatus = "supervisor/status";
    public const string SupervisorShutdown = "supervisor/shutdown";
    public const string SupervisorRestart = "supervisor/restart";
    public const string SupervisorLogsTail = "supervisor/logs/tail";

    // storage/* — архив и хранение (R0.8c): наша база транскриптов
    public const string StorageStats = "storage/stats";
    public const string StoragePrune = "storage/prune";
    public const string StorageExport = "storage/export";
    public const string StorageVacuum = "storage/vacuum";
    public const string StorageClear = "storage/clear";
}
