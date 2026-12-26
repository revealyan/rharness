using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Методы <c>skills/*</c> (docs/protocol.md, раздел 12): индекс навыков (массив записей), установленные, установка по id
/// из индекса, удаление, переключение. Ошибки — <see cref="RpcException"/>: SKILLS_REGISTRY_UNAVAILABLE,
/// REGISTRY_ITEM_NOT_FOUND, SKILL_INSTALL_FAILED (<c>invalidArchive</c>, <c>network</c>, <c>noSource</c>, <c>invalidId</c>),
/// INVALID_PARAMS (<c>id</c>, <c>enabled</c>).
/// </summary>
public sealed class SkillsApi(RpcConnection connection)
{
    /// <summary>Записи индекса по запросу (null — популярное/всё); <see cref="SkillRegistryEntry.Id"/> идёт в <see cref="InstallAsync"/>.</summary>
    public Task<SkillRegistryEntry[]> RegistryAsync(string? query = null, CancellationToken ct = default) =>
        connection.CallAsync<SkillRegistryEntry[]>(Methods.SkillsRegistry, new SkillsRegistryParams(query).ToJson(), ct);

    public Task<SkillsListResult> ListAsync(CancellationToken ct = default) =>
        connection.CallAsync<SkillsListResult>(Methods.SkillsList, ct);

    public Task<SkillInfo> InstallAsync(string id, CancellationToken ct = default) =>
        connection.CallAsync<SkillInfo>(Methods.SkillsInstall, new SkillIdParams(id).ToJson(), ct);

    public Task<EmptyResult> RemoveAsync(string id, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.SkillsRemove, new SkillIdParams(id).ToJson(), ct);

    /// <summary>Включённые навыки подаются сессиям каталогом <c>--add-dir</c>.</summary>
    public Task<SkillInfo> ToggleAsync(string id, bool enabled, CancellationToken ct = default) =>
        connection.CallAsync<SkillInfo>(Methods.SkillsToggle, new SkillsToggleParams(id, enabled).ToJson(), ct);
}
