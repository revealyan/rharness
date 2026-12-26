using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Методы <c>mcp/*</c> (docs/protocol.md, раздел 12): публичный реестр MCP (поиск страницами), свой реестр серверов,
/// установка (готовая спецификация или запись реестра — тогда спецификацию собирает супервизор), обновление, удаление,
/// переключение. Секреты в ответах — масками. Ошибки — <see cref="RpcException"/>: MCP_REGISTRY_UNAVAILABLE,
/// REGISTRY_ITEM_NOT_FOUND, MCP_INVALID_SPEC (<c>nameTaken</c>, <c>noTransport</c>, <c>unsupportedPackageRegistry</c>),
/// INVALID_PARAMS (имя, команда, url, <c>enabled</c>).
/// </summary>
public sealed class McpApi(RpcConnection connection)
{
    /// <summary>Страница реестра; <paramref name="cursor"/> — из <see cref="McpRegistryResult.NextCursor"/> прошлой страницы.</summary>
    public Task<McpRegistryResult> RegistryAsync(string? query = null, string? cursor = null, CancellationToken ct = default) =>
        connection.CallAsync<McpRegistryResult>(Methods.McpRegistry, new McpRegistryParams(query, cursor).ToJson(), ct);

    public Task<McpListResult> ListAsync(CancellationToken ct = default) =>
        connection.CallAsync<McpListResult>(Methods.McpList, ct);

    /// <summary>Сервер в реестр: <see cref="McpAddParams.Spec"/> (вручную) или <see cref="McpAddParams.RegistryId"/> с version
    /// и значениями <see cref="McpAddParams.Env"/>/<see cref="McpAddParams.Headers"/> — секретами, которые запросил пакет.</summary>
    public Task<McpServerInfo> AddAsync(McpAddParams parms, CancellationToken ct = default) =>
        connection.CallAsync<McpServerInfo>(Methods.McpAdd, parms.ToJson(), ct);

    /// <summary>Переименовать и/или заменить спецификацию целиком (секреты из <paramref name="spec"/> заменяются).</summary>
    public Task<McpServerInfo> UpdateAsync(string id, string? name = null, McpServerSpec? spec = null, CancellationToken ct = default) =>
        connection.CallAsync<McpServerInfo>(Methods.McpUpdate, new McpUpdateParams(id, name, spec).ToJson(), ct);

    public Task<EmptyResult> RemoveAsync(string id, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.McpRemove, new McpIdParams(id).ToJson(), ct);

    /// <summary>Включённые серверы попадают в <c>--mcp-config</c> новых сессий.</summary>
    public Task<McpServerInfo> ToggleAsync(string id, bool enabled, CancellationToken ct = default) =>
        connection.CallAsync<McpServerInfo>(Methods.McpToggle, new McpToggleParams(id, enabled).ToJson(), ct);
}
