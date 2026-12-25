namespace Rharness.Supervisor.Harnesses;

/// <summary>
/// По каталогу установки — полные пути точки входа харнеса (<c>node_modules\.bin\claude.cmd</c>) и приватного
/// <c>node.exe</c>, которым его запускать. Ничего не ищет в PATH (АДР-005).
/// </summary>
public sealed class HarnessLocator(HarnessVersions versions, HarnessRuntime runtime)
{
    /// <summary>Пути текущей версии или null — харнес не установлен (указателя current нет или он оборван).</summary>
    public HarnessPaths? Locate(HarnessDefinition harness)
    {
        var current = versions.GetCurrent(harness.Name);
        return current is null ? null : Locate(harness, current);
    }

    /// <summary>Пути конкретной версии — по раскладке каталога, независимо от того, установлена ли она.</summary>
    public HarnessPaths Locate(HarnessDefinition harness, string version)
    {
        var directory = versions.InstallDirectory(harness.Name, version);
        return new HarnessPaths(harness.Name, version, directory, Path.Combine(directory, harness.EntryPoint), runtime.NodeExecutable);
    }
}
