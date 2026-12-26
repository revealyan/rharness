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

    // foreign/* — чужие сессии харнеса в его родном хранилище (R0.3b): список, импорт в нашу базу, забыть
    public const string ForeignList = "foreign/list";
    public const string ForeignImport = "foreign/import";
    public const string ForeignForget = "foreign/forget";

    // approval/* — запрос прав (супервизор → оболочка) и ответ (оболочка → супервизор)
    public const string ApprovalRequest = "approval/request";
    public const string ApprovalRespond = "approval/respond";

    // files/* — файлы проекта (R0.7): дерево, чтение, картинки, слежение; files/changed — уведомление супервизора
    public const string FilesTree = "files/tree";
    public const string FilesRead = "files/read";
    public const string FilesImage = "files/image";
    public const string FilesWatch = "files/watch";
    public const string FilesUnwatch = "files/unwatch";
    public const string FilesChanged = "files/changed";

    // git/* — статус, дифф до коммита, история (R0.7)
    public const string GitStatus = "git/status";
    public const string GitDiff = "git/diff";
    public const string GitLog = "git/log";
    public const string GitShow = "git/show";
    public const string GitBranches = "git/branches";

    // mcp/* — публичный реестр MCP и наши серверы (R0.8b): поиск в реестре, свой реестр, установка, переключение
    public const string McpRegistry = "mcp/registry";
    public const string McpList = "mcp/list";
    public const string McpAdd = "mcp/add";
    public const string McpUpdate = "mcp/update";
    public const string McpRemove = "mcp/remove";
    public const string McpToggle = "mcp/toggle";

    // skills/* — индекс навыков и установленные (R0.8b)
    public const string SkillsRegistry = "skills/registry";
    public const string SkillsList = "skills/list";
    public const string SkillsInstall = "skills/install";
    public const string SkillsRemove = "skills/remove";
    public const string SkillsToggle = "skills/toggle";
}
