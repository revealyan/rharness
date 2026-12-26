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

// mcp/* — публичный реестр и наши серверы (R0.8b)
[JsonSerializable(typeof(McpRegistryParams))]
[JsonSerializable(typeof(McpRegistryResult))]
[JsonSerializable(typeof(McpRegistryEntry))]
[JsonSerializable(typeof(McpRepositoryInfo))]
[JsonSerializable(typeof(McpRegistryRemote))]
[JsonSerializable(typeof(McpRegistryHeader))]
[JsonSerializable(typeof(McpRegistryPackage))]
[JsonSerializable(typeof(McpRegistryVariable))]
[JsonSerializable(typeof(McpRegistryArgument))]
[JsonSerializable(typeof(McpListResult))]
[JsonSerializable(typeof(McpServerInfo))]
[JsonSerializable(typeof(McpServerSpec))]
[JsonSerializable(typeof(McpAddParams))]
[JsonSerializable(typeof(McpUpdateParams))]
[JsonSerializable(typeof(McpIdParams))]
[JsonSerializable(typeof(McpToggleParams))]

// skills/* — индекс и установленные навыки (R0.8b)
[JsonSerializable(typeof(SkillsRegistryParams))]
[JsonSerializable(typeof(SkillRegistryEntry[]))]
[JsonSerializable(typeof(SkillsListResult))]
[JsonSerializable(typeof(SkillInfo))]
[JsonSerializable(typeof(SkillIdParams))]
[JsonSerializable(typeof(SkillsToggleParams))]

// события session/event — union по kind
[JsonSerializable(typeof(SessionEvent))]
public sealed partial class ProtocolJson : JsonSerializerContext;
