namespace Rharness.Protocol;

/// <summary>
/// Коды ошибок JSON-RPC 2.0 канала (docs/protocol.md, раздел 6). На проводе <c>code</c> — число,
/// поэтому <see cref="RpcError.Code"/> — int, а enum называет известные значения для фабрик.
/// Новые коды добавляются в конец; занятые номера не переиспользуются.
/// </summary>
public enum RpcErrorCode
{
    // Стандартные JSON-RPC 2.0
    ParseError = -32700,
    InvalidRequest = -32600,
    MethodNotFound = -32601,
    InvalidParams = -32602,
    InternalServerError = -32603,

    // Определённые реализацией (диапазон -32000…-32099)
    NotInitialized = -32000,
    ProtocolVersionMismatch = -32001,
    HarnessUnknown = -32002,
    HarnessNotInstalled = -32003,
    HarnessInstallFailed = -32004,
    HarnessStartFailed = -32005,
    HandshakeTimeout = -32006,
    AccountNotFound = -32007,
    AccountInvalid = -32008,
    ProjectNotFound = -32009,
    SessionNotFound = -32010,
    SessionBusy = -32011,
    ApprovalNotFound = -32012,
    ApprovalExpired = -32013,
    NotSupported = -32014,
    SupervisorBusy = -32015,
    ProcessDied = -32016,

    // Файлы и git (R0.7) — диапазон -32020…-32029
    GitNotFound = -32020,
    NotARepository = -32021,
    FileNotFound = -32022,
    FileTooLarge = -32023,
    GitFailed = -32024,

    // Реестры MCP и skills (R0.8b) — диапазон -32040…-32049
    McpRegistryUnavailable = -32040,
    RegistryItemNotFound = -32041,
    McpInvalidSpec = -32042,
    SkillsRegistryUnavailable = -32043,
    SkillInstallFailed = -32044,
    ProjectUnknown = -32017,

    // Remote control (R0.10a) — диапазон -32050…-32059
    RemoteUnauthorized = -32050,
}
