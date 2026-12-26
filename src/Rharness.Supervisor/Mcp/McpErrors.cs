using System.Text.Json.Nodes;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Mcp;

/// <summary>
/// Ошибки <c>mcp/*</c> и <c>skills/*</c> (docs/protocol.md, раздел 6): -32040/-32043 — реестр недоступен,
/// -32041 — записи нет, -32042 — негодная спецификация, -32044 — установка навыка не удалась.
/// <c>data</c>: null-поля не пишутся; английская строка — для лога, оболочка берёт текст по коду и reason.
/// </summary>
internal static class RegistryErrors
{
    public const string McpServer = "mcpServer";

    public const string Skill = "skill";

    public static RpcException McpRegistryUnavailable(string reason, string? detail) =>
        Fail(RpcErrorCode.McpRegistryUnavailable, "mcp registry unavailable", ("reason", reason), ("detail", detail));

    public static RpcException SkillsRegistryUnavailable(string reason, string? detail) =>
        Fail(RpcErrorCode.SkillsRegistryUnavailable, "skills registry unavailable", ("reason", reason), ("detail", detail));

    /// <summary>-32041: сервер или навык с таким id не найден — в нашем реестре или в публичном.</summary>
    public static RpcException NotFound(string id, string kind) =>
        Fail(RpcErrorCode.RegistryItemNotFound, "registry item not found", ("id", id), ("kind", kind));

    public static RpcException InvalidSpec(string reason, string? field = null, string? detail = null) =>
        Fail(RpcErrorCode.McpInvalidSpec, "invalid mcp spec", ("reason", reason), ("field", field), ("detail", detail));

    public static RpcException SkillInstallFailed(string id, string reason, string? detail = null) =>
        Fail(RpcErrorCode.SkillInstallFailed, "skill install failed", ("id", id), ("reason", reason), ("detail", detail));

    /// <summary>-32602: обязательное поле отсутствует или пусто.</summary>
    public static RpcException Missing(string field) => new(HostErrors.InvalidParams(field, "missing"));

    public static string Require(string? value, string field) => !string.IsNullOrEmpty(value) ? value : throw Missing(field);

    private static RpcException Fail(RpcErrorCode code, string message, params (string Name, string? Value)[] fields)
    {
        var data = new JsonObject();
        foreach (var (name, value) in fields)
        {
            if (value is not null)
            {
                data[name] = value;
            }
        }

        return new RpcException(code, message, HostErrors.Data(data));
    }
}
