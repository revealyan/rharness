using System.Text.Json;
using System.Text.Json.Nodes;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Ошибки блока Sessions по docs/protocol.md (раздел 6): обработчик бросает <see cref="RpcException"/>, роутер
/// превращает её в ответ <c>error</c> с тем же кодом и <c>data</c>. Английская строка — для лога, оболочка
/// берёт свой текст по коду. Обязательные поля проверяем сами: STJ не бросает на отсутствующем поле, а пишет null.
/// </summary>
public static class SessionErrors
{
    /// <summary>-32602: обязательное поле отсутствует или пусто.</summary>
    public static RpcException Missing(string field) => new(HostErrors.InvalidParams(field, "missing"));

    /// <summary>Проверка обязательного строкового поля (params без него читаются как null).</summary>
    public static string Require(string? value, string field) => !string.IsNullOrEmpty(value) ? value : throw Missing(field);

    public static RpcException HarnessUnknown(string harness) =>
        Fail(RpcErrorCode.HarnessUnknown, "harness unknown", Data(("harness", harness)));

    public static RpcException HarnessNotInstalled(string harness) =>
        Fail(RpcErrorCode.HarnessNotInstalled, "harness not installed", Data(("harness", harness)));

    /// <summary>-32005: процесс умер (или не запустился) до init; <paramref name="detail"/> — текст исключения запуска, когда кода выхода нет.</summary>
    public static RpcException HarnessStartFailed(int? exitCode, string? stderrTail, string? detail = null) =>
        Fail(RpcErrorCode.HarnessStartFailed, "harness start failed", Data(("exitCode", exitCode), ("stderrTail", stderrTail ?? detail)));

    public static RpcException HandshakeTimeout(TimeSpan timeout, string? stderrTail) =>
        Fail(RpcErrorCode.HandshakeTimeout, "handshake timeout", Data(("timeoutMs", (int)timeout.TotalMilliseconds), ("stderrTail", stderrTail)));

    public static RpcException AccountNotFound(string accountId) =>
        Fail(RpcErrorCode.AccountNotFound, "account not found", Data(("accountId", accountId)));

    public static RpcException AccountInvalid(string accountId, AccountStatus status, string? detail) =>
        Fail(RpcErrorCode.AccountInvalid, "account invalid", Data(("accountId", accountId), ("status", Wire(status)), ("detail", detail)));

    public static RpcException ProjectNotFound(string projectPath) =>
        Fail(RpcErrorCode.ProjectNotFound, "project not found", Data(("projectPath", projectPath)));

    /// <summary>-32017: проекта с таким id нет в списке (убран или никогда не было).</summary>
    public static RpcException ProjectUnknown(string projectId) =>
        Fail(RpcErrorCode.ProjectUnknown, "project unknown", Data(("projectId", projectId)));

    public static RpcException SessionNotFound(string sessionId) =>
        Fail(RpcErrorCode.SessionNotFound, "session not found", Data(("sessionId", sessionId)));

    public static RpcException SessionBusy(string sessionId) =>
        Fail(RpcErrorCode.SessionBusy, "session busy", Data(("sessionId", sessionId)));

    public static RpcException ApprovalNotFound(string approvalId) =>
        Fail(RpcErrorCode.ApprovalNotFound, "approval not found", Data(("approvalId", approvalId)));

    /// <summary>-32013: ответ пришёл после таймаута — харнесу уже передано deny.</summary>
    public static RpcException ApprovalExpired(string approvalId) =>
        Fail(RpcErrorCode.ApprovalExpired, "approval expired", Data(("approvalId", approvalId), ("decision", "deny")));

    public static RpcException SupervisorBusy(string operation) =>
        Fail(RpcErrorCode.SupervisorBusy, "supervisor busy", Data(("operation", operation)));

    public static RpcException ProcessDied(string sessionId, int? exitCode, string? stderrTail) =>
        Fail(RpcErrorCode.ProcessDied, "process died", Data(("sessionId", sessionId), ("exitCode", exitCode), ("stderrTail", stderrTail)));

    public static RpcException NotSupported(string feature) => new(HostErrors.NotSupported(feature));

    /// <summary>-32602 <c>{field: "attachments", reason, name?}</c> (R0.4): <c>tooLarge</c> · <c>missingData</c> · <c>invalid</c> ·
    /// <c>unsupportedAttachment</c> (харнес не примет) · <c>invalidData</c> (base64 битый); <paramref name="name"/> — какое вложение.</summary>
    public static RpcException Attachments(string reason, string? name) =>
        Fail(RpcErrorCode.InvalidParams, "Invalid params", Data(("field", "attachments"), ("reason", reason), ("name", name)));

    /// <summary>Имя enum на проводе — camelCase строкой, как его пишет протокол.</summary>
    private static string Wire<T>(T value) where T : struct, Enum
    {
        var name = value.ToString();
        return name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];
    }

    /// <summary><c>data</c> ошибки: null-поля не пишутся (необязательные поля в спецификации помечены <c>?</c>).</summary>
    private static JsonElement Data(params (string Name, object? Value)[] fields)
    {
        var obj = new JsonObject();
        foreach (var (name, value) in fields)
        {
            switch (value)
            {
                case null:
                    break;
                case int number:
                    obj[name] = number;
                    break;
                case string text:
                    obj[name] = text;
                    break;
                default:
                    throw new InvalidOperationException($"Поле {name}: тип {value.GetType().Name} не поддерживается.");
            }
        }

        return HostErrors.Data(obj);
    }

    private static RpcException Fail(RpcErrorCode code, string message, JsonElement data) => new(code, message, data);
}
