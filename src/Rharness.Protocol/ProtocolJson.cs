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

// события session/event — union по kind
[JsonSerializable(typeof(SessionEvent))]
public sealed partial class ProtocolJson : JsonSerializerContext;
