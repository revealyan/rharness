using System.Text.Json;
using Rharness.Supervisor.Accounts;

namespace Rharness.Supervisor.Mcp;

/// <summary>
/// Секреты MCP-серверов (значения env и headers) в общем <see cref="ISecretStore"/> — один блоб под id сервера
/// (<c>mcp_…</c>, валиден как имя файла секрета). В ответах канала значения маскируются <see cref="SecretMask"/>:
/// ключ видно, значение — только хвост.
/// </summary>
public sealed class McpSecrets(ISecretStore secrets)
{
    public McpSecretBlob Get(string serverId)
    {
        var json = secrets.Get(serverId);
        if (string.IsNullOrEmpty(json))
        {
            return new McpSecretBlob(null, null);
        }

        try
        {
            return JsonSerializer.Deserialize(json, McpJson.Files.McpSecretBlob) ?? new McpSecretBlob(null, null);
        }
        catch (JsonException)
        {
            return new McpSecretBlob(null, null); // битый блоб — считаем пустым: значения всё равно не восстановить
        }
    }

    public void Set(string serverId, McpSecretBlob blob)
    {
        if (blob.IsEmpty)
        {
            secrets.Delete(serverId);
        }
        else
        {
            secrets.Set(serverId, JsonSerializer.Serialize(blob, McpJson.Files.McpSecretBlob));
        }
    }

    public void Delete(string serverId) => secrets.Delete(serverId);

    /// <summary>Ключи с масками значений — для <c>mcp/list</c> и ответов add/update/toggle.</summary>
    public static Dictionary<string, string>? Mask(Dictionary<string, string>? values) =>
        values is null ? null : values.ToDictionary(pair => pair.Key, pair => SecretMask.Of(pair.Value), StringComparer.Ordinal);
}
