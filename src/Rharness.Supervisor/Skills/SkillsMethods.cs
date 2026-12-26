using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Mcp;

namespace Rharness.Supervisor.Skills;

/// <summary>
/// Обработчики <c>skills/*</c>: индекс (массив записей), установленные (путь — только у включённого, чей SKILL.md на месте),
/// установка, удаление, переключение. Ошибки: -32043 индекс, -32041 незнакомый id, -32044 установка, -32602 обязательные поля.
/// </summary>
public sealed class SkillsMethods(SkillInstaller installer, SkillStore store, SkillsRegistryClient registry, IFileSystem fileSystem)
{
    public Task<SkillRegistryEntry[]> RegistryAsync(SkillsRegistryParams parms, CancellationToken ct) => registry.SearchAsync(parms.Query, ct);

    public Task<SkillsListResult> ListAsync(EmptyResult _, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(new SkillsListResult(store.List().Select(ToInfo).ToArray()));
    }

    public async Task<SkillInfo> InstallAsync(SkillIdParams parms, CancellationToken ct) =>
        ToInfo(await installer.InstallAsync(RegistryErrors.Require(parms.Id, "id"), ct));

    public Task<EmptyResult> RemoveAsync(SkillIdParams parms, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        installer.Remove(parms.Id);
        return Task.FromResult(new EmptyResult());
    }

    public Task<SkillInfo> ToggleAsync(SkillsToggleParams parms, CancellationToken ct)
    {
        if (parms.Enabled is not { } enabled)
        {
            throw RegistryErrors.Missing("enabled");
        }

        return Task.FromResult(ToInfo(installer.SetEnabled(parms.Id, enabled)));
    }

    private SkillInfo ToInfo(SkillRecord record)
    {
        var view = store.ViewOf(SkillIds.DirectoryName(record.Id));
        var present = record.Enabled && fileSystem.FileExists(Path.Combine(view, SkillStore.SkillFile));
        return new SkillInfo(record.Id, record.Name, record.Enabled, record.Description, record.Version, record.Source, present ? view : null);
    }
}
