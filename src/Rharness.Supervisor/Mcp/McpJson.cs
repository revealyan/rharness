using System.Text.Json;
using System.Text.Json.Serialization;
using Rharness.Protocol;

namespace Rharness.Supervisor.Mcp;

/// <summary>Id MCP-сервера в нашем реестре: <c>mcp_</c> + 12 hex; годится ключом хранилища секретов (буквы, цифры, <c>_</c>).</summary>
public static class McpIds
{
    public const string Prefix = "mcp_";

    public static string New() => Prefix + Guid.NewGuid().ToString("N")[..12];

    /// <summary>
    /// Имя сервера — ключ в <c>mcpServers</c> конфига Claude Code: буквы, цифры, <c>_</c> и <c>-</c>, до 64. Имена
    /// встроенных серверов Claude Code зарезервированы (он такой пропускает с предупреждением).
    /// </summary>
    public static bool IsValidName(string? name) =>
        name is { Length: > 0 and <= 64 } && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')
        && name is not ("workspace" or "claude-in-chrome" or "computer-use");
}

/// <summary>
/// Содержимое колонки <c>spec</c>: спецификация без секретов (транспорт, команда, аргументы, url) и происхождение —
/// из реестра (id и версия записи) или вручную. Значения env и headers — в <see cref="McpSecretBlob"/>.
/// </summary>
public sealed record McpSpecDocument(
    McpTransport Transport,
    McpSource Source,
    string? Command = null,
    string[]? Args = null,
    string? Url = null,
    string? RegistryId = null,
    string? RegistryVersion = null);

/// <summary>Секреты сервера одним блобом в <c>ISecretStore</c> под id сервера (DPAPI-файл в <c>secrets\</c>).</summary>
public sealed record McpSecretBlob(Dictionary<string, string>? Env, Dictionary<string, string>? Headers)
{
    public bool IsEmpty => Env is not { Count: > 0 } && Headers is not { Count: > 0 };
}

/// <summary>
/// Source-gen контекст блока MCP для собственных файлов (база, секреты): camelCase, enum строками, читаемая
/// кириллица — как <c>AccountStoreJson.Files</c>.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(McpSpecDocument))]
[JsonSerializable(typeof(McpSecretBlob))]
internal sealed partial class McpJson : JsonSerializerContext
{
    public static McpJson Files { get; } = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });
}
