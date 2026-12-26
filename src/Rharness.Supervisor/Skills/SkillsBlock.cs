using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Skills;

/// <summary>
/// Блок Skills целиком — как его собирает composition root: индекс (клиент + <c>registry.json</c>), реестр установленных,
/// установщик и обработчики. <see cref="AddDirPathIfEnabled"/> зовёт RunSpecBuilder при старте сессии — каталог
/// <c>skills</c> под флаг <c>--add-dir</c>, если есть включённые навыки, иначе null.
/// </summary>
public sealed class SkillsBlock
{
    public SkillStore Store { get; }

    public SkillsRegistryClient Registry { get; }

    public SkillsMethods Methods { get; }

    public SkillsBlock(IFileSystem fileSystem, IPathProvider paths, Func<HttpClient> http, TimeSpan? indexTimeout = null, Func<DateTimeOffset>? clock = null)
    {
        Store = new SkillStore(fileSystem, paths);
        Registry = new SkillsRegistryClient(fileSystem, paths, http, indexTimeout, clock);
        Methods = new SkillsMethods(new SkillInstaller(fileSystem, Store, Registry, http), Store, Registry, fileSystem);
    }

    /// <summary>Корень для <c>--add-dir</c> (каталоги витрины на месте) или null — навыков включённых нет, флаг не подаём.</summary>
    public string? AddDirPathIfEnabled()
    {
        if (!Store.HasEnabled())
        {
            return null;
        }

        Store.EnsureDirectories();
        return Store.Root;
    }
}
