using System.Text.Json;
using System.Text.Json.Nodes;
using Rharness.Protocol;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Ошибки <c>accounts/*</c> и <c>harnesses/*</c> по docs/protocol.md (раздел 6): обработчик бросает
/// <see cref="RpcException"/>, роутер превращает её в ответ <c>error</c> с тем же кодом и <c>data</c>.
/// Английская строка — для лога, оболочка берёт свой текст по коду. Обязательные поля проверяем сами:
/// STJ читает отсутствующую строку как null и не бросает.
/// </summary>
public static class ResourceErrors
{
    /// <summary>-32602: обязательное поле отсутствует или пусто.</summary>
    public static RpcException Missing(string field) => new(HostErrors.InvalidParams(field, "missing"));

    /// <summary>-32602: <c>baseUrl</c> — не абсолютный http(s)-адрес.</summary>
    public static RpcException InvalidBaseUrl() => new(HostErrors.InvalidParams("baseUrl", "invalid"));

    /// <summary>-32008: статус аккаунта не <c>valid</c> — с данными ошибки, как в SessionErrors.</summary>
    public static RpcException AccountInvalid(string accountId, string status, string? detail) =>
        Fail(RpcErrorCode.AccountInvalid, "account invalid", ("accountId", accountId), ("status", status), ("detail", detail));

    /// <summary>Проверка обязательного строкового поля (params без него читаются как null).</summary>
    public static string Require(string? value, string field) => !string.IsNullOrEmpty(value) ? value : throw Missing(field);

    public static RpcException HarnessUnknown(string harness) =>
        Fail(RpcErrorCode.HarnessUnknown, "harness unknown", ("harness", harness));

    public static RpcException HarnessNotInstalled(string harness) =>
        Fail(RpcErrorCode.HarnessNotInstalled, "harness not installed", ("harness", harness));

    /// <summary>-32004: причина одной фразой и хвост вывода процесса (сеть, checksum, npm) — из <c>HarnessInstallException</c>.</summary>
    public static RpcException HarnessInstallFailed(string harness, string reason, string? outputTail) =>
        Fail(RpcErrorCode.HarnessInstallFailed, "harness install failed", ("harness", harness), ("reason", reason), ("outputTail", outputTail));

    public static RpcException AccountNotFound(string accountId) =>
        Fail(RpcErrorCode.AccountNotFound, "account not found", ("accountId", accountId));

    /// <summary>-32015: одна установка или один логин за раз; <paramref name="operation"/> — имя метода.</summary>
    public static RpcException SupervisorBusy(string operation) =>
        Fail(RpcErrorCode.SupervisorBusy, "supervisor busy", ("operation", operation));

    public static RpcException NotSupported(string feature) => new(HostErrors.NotSupported(feature));

    /// <summary><c>data</c> ошибки: null-поля не пишутся (необязательные поля в спецификации помечены <c>?</c>).</summary>
    private static JsonElement Data(params (string Name, string? Value)[] fields)
    {
        var obj = new JsonObject();
        foreach (var (name, value) in fields)
        {
            if (value is not null)
            {
                obj[name] = value;
            }
        }

        return HostErrors.Data(obj);
    }

    private static RpcException Fail(RpcErrorCode code, string message, params (string Name, string? Value)[] data) =>
        new(code, message, Data(data));
}
