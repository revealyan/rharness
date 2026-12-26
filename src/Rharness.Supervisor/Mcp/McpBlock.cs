using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Mcp;

/// <summary>
/// Блок MCP целиком — как его собирает composition root: реестр (SQLite), секреты (общее хранилище), файл конфига,
/// клиент публичного реестра и обработчики. Каждое изменение реестра пересобирает <c>mcp\config.json</c>;
/// <see cref="ConfigPathIfEnabled"/> зовёт RunSpecBuilder при старте сессии — путь флага <c>--mcp-config</c> или null.
/// </summary>
public sealed class McpBlock : IDisposable
{
    public McpServerStore Store { get; }

    public McpConfigFile Config { get; }

    public McpMethods Methods { get; }

    private readonly McpSecrets secrets;

    public McpBlock(IFileSystem fileSystem, IPathProvider paths, ISecretStore secretStore, Func<HttpClient> http, TimeSpan? registryTimeout = null, Func<DateTimeOffset>? clock = null)
    {
        Store = McpServerStore.Open(paths);
        secrets = new McpSecrets(secretStore);
        Config = new McpConfigFile(fileSystem, paths);
        Methods = new McpMethods(new McpRegistryClient(http, registryTimeout, clock), Store, secrets, RefreshConfig);
        RefreshConfig();
    }

    /// <summary>Путь конфига, если есть включённые серверы (файл на месте — иначе пересобираем); нет — null, флаг не подаём.</summary>
    public string? ConfigPathIfEnabled()
    {
        if (!Store.HasEnabled())
        {
            return null;
        }

        RefreshConfig(); // секреты и состав могли измениться с прошлой записи — файл дешёвый, собираем заново
        return Config.ExistingPath();
    }

    /// <summary>Файл конфига из включённых серверов; нет включенных — файл удаляется.</summary>
    public void RefreshConfig() => Config.Write(Store.List().Where(record => record.Enabled).ToArray(), secrets);

    public void Dispose() => Store.Dispose();
}
