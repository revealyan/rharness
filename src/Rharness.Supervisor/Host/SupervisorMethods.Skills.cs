using Rharness.Protocol;
using Rharness.Supervisor.Skills;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Регистрация <c>skills/*</c> в реестре методов (R0.8b, раздел 12 протокола): блок <see cref="SkillsMethods"/> подключён —
/// настоящие обработчики; не подключён — методы известны, но отвечают NOT_SUPPORTED.
/// </summary>
public static partial class SupervisorMethods
{
    public static readonly string[] SkillsMethodNames =
    [
        Methods.SkillsRegistry, Methods.SkillsList, Methods.SkillsInstall, Methods.SkillsRemove, Methods.SkillsToggle,
    ];

    public static void RegisterSkills(this MethodRouter router, SkillsMethods skills)
    {
        router.Register<SkillsRegistryParams, SkillRegistryEntry[]>(Methods.SkillsRegistry, skills.RegistryAsync);
        router.Register<EmptyResult, SkillsListResult>(Methods.SkillsList, skills.ListAsync);
        router.Register<SkillIdParams, SkillInfo>(Methods.SkillsInstall, skills.InstallAsync);
        router.Register<SkillIdParams, EmptyResult>(Methods.SkillsRemove, skills.RemoveAsync);
        router.Register<SkillsToggleParams, SkillInfo>(Methods.SkillsToggle, skills.ToggleAsync);
    }

    public static void RegisterSkillsStubs(this MethodRouter router)
    {
        foreach (var method in SkillsMethodNames)
        {
            router.RegisterNotSupported(method);
        }
    }
}
