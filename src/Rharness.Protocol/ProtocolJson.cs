using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Rharness.Protocol;

/// <summary>
/// Единственный source-gen контекст сборки: отражение выключено на уровне runtime (Directory.Build.props),
/// весь JSON идёт через <see cref="Wire"/>. Свойства — camelCase; null-поля не пишутся (необязательные поля <c>?</c>
/// из спецификации); enum — строки camelCase (<c>"oauth"</c>, <c>"acceptEdits"</c>).
/// События — union по <c>kind</c>: <see cref="SessionEvent"/> читается как базовый тип, source-gen подставит наследника.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(RpcMessage))]
[JsonSerializable(typeof(RpcError))]
[JsonSerializable(typeof(JsonObject))]

// initialize
[JsonSerializable(typeof(InitializeParams))]
[JsonSerializable(typeof(ClientInfo))]
[JsonSerializable(typeof(InitializeResult))]

// accounts
[JsonSerializable(typeof(AccountsDetectParams))]
[JsonSerializable(typeof(AccountsListParams))]
[JsonSerializable(typeof(AccountsValidateParams))]
[JsonSerializable(typeof(AccountsValidateResult))]
[JsonSerializable(typeof(AccountsLoginParams))]
[JsonSerializable(typeof(AccountsLoginResult))]
[JsonSerializable(typeof(AccountsResult))]
[JsonSerializable(typeof(AccountInfo))]
[JsonSerializable(typeof(LoginFinishedNotification))]
[JsonSerializable(typeof(AccountsCreateParams))]
[JsonSerializable(typeof(AccountsUpdateParams))]
[JsonSerializable(typeof(AccountsDeleteParams))]
[JsonSerializable(typeof(AccountsModelsParams))]
[JsonSerializable(typeof(AccountsModelsResult))]
[JsonSerializable(typeof(ModelInfo))]
[JsonSerializable(typeof(AccountResult))]
[JsonSerializable(typeof(DefaultsGetParams))]
[JsonSerializable(typeof(DefaultsSetParams))]
[JsonSerializable(typeof(HarnessDefault))]

// R0.8c: accounts/usage, accounts/usageChanged
[JsonSerializable(typeof(AccountsUsageParams))]
[JsonSerializable(typeof(AccountsUsageResult))]
[JsonSerializable(typeof(AccountsUsageChangedNotification))]
[JsonSerializable(typeof(UsageWindow))]

// R0.8c: supervisor/* — жизненный цикл
[JsonSerializable(typeof(SupervisorStatusResult))]
[JsonSerializable(typeof(SupervisorShutdownParams))]
[JsonSerializable(typeof(SupervisorShutdownResult))]
[JsonSerializable(typeof(SupervisorRestartResult))]
[JsonSerializable(typeof(SupervisorLogsTailParams))]
[JsonSerializable(typeof(SupervisorLogsTailResult))]

// R0.8c: storage/* — архив и хранение
[JsonSerializable(typeof(StorageStatsResult))]
[JsonSerializable(typeof(StorageSessionsStats))]
[JsonSerializable(typeof(StoragePruneParams))]
[JsonSerializable(typeof(StoragePruneResult))]
[JsonSerializable(typeof(StorageExportParams))]
[JsonSerializable(typeof(StorageExportResult))]
[JsonSerializable(typeof(StorageClearParams))]
[JsonSerializable(typeof(StorageClearResult))]

// harnesses
[JsonSerializable(typeof(HarnessesCatalogResult))]
[JsonSerializable(typeof(CatalogEntry))]
[JsonSerializable(typeof(HarnessesInstallParams))]
[JsonSerializable(typeof(HarnessesInstallResult))]
[JsonSerializable(typeof(HarnessesStatusResult))]
[JsonSerializable(typeof(HarnessStatus))]
[JsonSerializable(typeof(InstallProgressNotification))]

// env
[JsonSerializable(typeof(EnvDetectResult))]
[JsonSerializable(typeof(EnvTool))]

// session
[JsonSerializable(typeof(SessionStartParams))]
[JsonSerializable(typeof(SessionStartResult))]
[JsonSerializable(typeof(SessionSendMessageParams))]
[JsonSerializable(typeof(SessionInterruptParams))]
[JsonSerializable(typeof(SessionCloseParams))]
[JsonSerializable(typeof(SessionListResult))]
[JsonSerializable(typeof(SessionInfo))]
[JsonSerializable(typeof(SessionHistoryParams))]
[JsonSerializable(typeof(SessionHistoryResult))]
[JsonSerializable(typeof(SessionRenameParams))]
[JsonSerializable(typeof(EmptyResult))]

// foreign/* — чужие сессии харнеса (R0.3b)
[JsonSerializable(typeof(ForeignListParams))]
[JsonSerializable(typeof(ForeignListResult))]
[JsonSerializable(typeof(ForeignSessionInfo))]
[JsonSerializable(typeof(ForeignImportParams))]
[JsonSerializable(typeof(ForeignImportResult))]
[JsonSerializable(typeof(ForeignForgetParams))]
// задачи стикера и меню команд (R0.6)
[JsonSerializable(typeof(SessionTasksParams))]
[JsonSerializable(typeof(SessionTasksResult))]
[JsonSerializable(typeof(SessionTask))]
[JsonSerializable(typeof(SessionTasksChangedNotification))]
[JsonSerializable(typeof(SessionCommandsParams))]
[JsonSerializable(typeof(SessionCommandsResult))]
[JsonSerializable(typeof(SessionCommandInfo))]
[JsonSerializable(typeof(SessionCommandParams))]

// процессы и порты (R0.6)
[JsonSerializable(typeof(SessionFilterParams))]
[JsonSerializable(typeof(ProcessListResult))]
[JsonSerializable(typeof(ProcessInfo))]
[JsonSerializable(typeof(PortsListResult))]
[JsonSerializable(typeof(PortInfo))]
[JsonSerializable(typeof(ProcessWatchParams))]
[JsonSerializable(typeof(ProcessUnwatchParams))]
[JsonSerializable(typeof(ProcessSnapshotNotification))]

// approval
[JsonSerializable(typeof(ApprovalRequestParams))]
[JsonSerializable(typeof(ApprovalRespondParams))]

// files (R0.7)
[JsonSerializable(typeof(FilesTreeParams))]
[JsonSerializable(typeof(FilesTreeResult))]
[JsonSerializable(typeof(FileEntry))]
[JsonSerializable(typeof(FilesReadParams))]
[JsonSerializable(typeof(FilesReadResult))]
[JsonSerializable(typeof(FilesImageParams))]
[JsonSerializable(typeof(FilesImageResult))]
[JsonSerializable(typeof(FilesWatchParams))]
[JsonSerializable(typeof(FilesUnwatchParams))]
[JsonSerializable(typeof(FilesChangedNotification))]

// git (R0.7)
[JsonSerializable(typeof(GitStatusParams))]
[JsonSerializable(typeof(GitStatusResult))]
[JsonSerializable(typeof(FileChange))]
[JsonSerializable(typeof(GitDiffParams))]
[JsonSerializable(typeof(GitDiffResult))]
[JsonSerializable(typeof(FileDiff))]
[JsonSerializable(typeof(DiffHunk))]
[JsonSerializable(typeof(DiffLine))]
[JsonSerializable(typeof(GitLogParams))]
[JsonSerializable(typeof(GitLogResult))]
[JsonSerializable(typeof(CommitInfo))]
[JsonSerializable(typeof(CommitStats))]
[JsonSerializable(typeof(GitShowParams))]
[JsonSerializable(typeof(GitShowResult))]
[JsonSerializable(typeof(GitBranchesParams))]
[JsonSerializable(typeof(GitBranchesResult))]
[JsonSerializable(typeof(BranchInfo))]

// события session/event — union по kind
[JsonSerializable(typeof(SessionEvent))]
public sealed partial class ProtocolJson : JsonSerializerContext;
