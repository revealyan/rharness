using System.Text.Json.Nodes;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Mcp;

/// <summary>
/// Файл <c>mcp\config.json</c> в каталоге данных — конфиг для <c>claude --mcp-config</c> (формат <c>.mcp.json</c>:
/// <c>{"mcpServers":{name:{command,args,env} | {type,url,headers}}}</c>). Пересобирается целиком при каждом изменении
/// реестра и на старте; только включённые серверы; нет включённых — файл удаляется, флаг не подаётся.
/// <c>--strict-mcp-config</c> не ставим: серверы пользователя из его настроек остаются в силе.
/// </summary>
public sealed class McpConfigFile(IFileSystem fileSystem, IPathProvider paths)
{
    public const string DirectoryName = "mcp";

    public const string FileName = "config.json";

    public string Path => System.IO.Path.Combine(paths.Root, DirectoryName, FileName);

    public bool Exists => fileSystem.FileExists(Path);

    /// <summary>Пишет конфиг из <paramref name="enabled"/> (секреты подставляются значениями); пусто — удаляет файл.</summary>
    public string? Write(IReadOnlyList<McpServerRecord> enabled, McpSecrets secrets)
    {
        if (enabled.Count == 0)
        {
            fileSystem.DeleteFile(Path);
            return null;
        }

        var servers = new JsonObject();
        foreach (var record in enabled)
        {
            servers[record.Name] = McpSpecFactory.ToConfig(record.Spec, secrets.Get(record.Id));
        }

        AtomicFile.WriteText(fileSystem, Path, new JsonObject { ["mcpServers"] = servers }.ToJsonString());
        return Path;
    }

    /// <summary>Путь, если файл на месте — иначе null (флаг <c>--mcp-config</c> в команду не попадает).</summary>
    public string? ExistingPath() => Exists ? Path : null;
}
