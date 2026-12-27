namespace Rharness.Adapters.Codex;

/// <summary>
/// Имена в протоколе Codex app-server (АДР-007; JSON-RPC 2.0 по stdio, поле «jsonrpc» на проводе нет).
/// Сверено с исходниками openai/codex app-server-protocol v2 и документацией на версию пакета 0.180.0;
/// дрейф имён между версиями ловится тестами на фикстурах.
/// </summary>
internal static class CodexProtocol
{
    // наши запросы
    public const string Initialize = "initialize";
    public const string Initialized = "initialized";
    public const string ThreadStart = "thread/start";
    public const string ThreadResume = "thread/resume";
    public const string TurnStart = "turn/start";
    public const string TurnInterrupt = "turn/interrupt";

    // уведомления хода и элементов
    public const string TurnStarted = "turn/started";
    public const string TurnCompleted = "turn/completed";
    public const string TokenUsageUpdated = "thread/tokenUsage/updated";
    public const string ItemStarted = "item/started";
    public const string ItemCompleted = "item/completed";
    public const string AgentMessageDelta = "item/agentMessage/delta";
    public const string ReasoningSummaryDelta = "item/reasoning/summaryTextDelta";
    public const string ReasoningTextDelta = "item/reasoning/textDelta";
    public const string ServerRequestResolved = "serverRequest/resolved";
    public const string Error = "error";

    // запросы харнеса к нам (права, вопросы)
    public const string CommandRequestApproval = "item/commandExecution/requestApproval";
    public const string FileChangeRequestApproval = "item/fileChange/requestApproval";
    public const string ToolRequestUserInput = "item/tool/requestUserInput";

    // item.type (camelCase)
    public const string AgentMessage = "agentMessage";
    public const string Reasoning = "reasoning";
    public const string CommandExecution = "commandExecution";
    public const string FileChange = "fileChange";
    public const string McpToolCall = "mcpToolCall";
    public const string WebSearch = "webSearch";
    public const string UserMessage = "userMessage";
    public const string ContextCompaction = "contextCompaction";

    // статусы элементов и хода
    public const string Completed = "completed";
    public const string Failed = "failed";
    public const string Declined = "declined";
    public const string Interrupted = "interrupted";
    public const string InProgress = "inProgress";

    // решения по запросу прав
    public const string Accept = "accept";
    public const string AcceptForSession = "acceptForSession";
    public const string Decline = "decline";

    // approval_policy (camelCase) и sandbox в запросе thread/start (SandboxMode — kebab-case; найдено живьём:
    // «unknown variant `workspaceWrite`, expected one of `read-only`, `workspace-write`, `danger-full-access`»)
    public const string Untrusted = "untrusted";
    public const string UnlessTrusted = "unlessTrusted";
    public const string OnRequest = "onRequest";
    public const string Never = "never";
    public const string SandboxReadOnly = "read-only";
    public const string SandboxWorkspaceWrite = "workspace-write";
    public const string SandboxDangerFullAccess = "danger-full-access";

    // sandbox.type в ответе thread/start (SandboxPolicy — camelCase)
    public const string PolicyReadOnly = "readOnly";
    public const string PolicyWorkspaceWrite = "workspaceWrite";
    public const string PolicyDangerFullAccess = "dangerFullAccess";

    /// <summary>Имя клиента в initialize — для логов соответствия OpenAI (Compliance Logs).</summary>
    public const string ClientName = "rharness";
}
