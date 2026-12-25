namespace Rharness.Supervisor.Harnesses;

/// <summary>Где лежит установленная версия харнеса: каталог, точка входа и приватный Node, которым её запускать.</summary>
public sealed record HarnessPaths(
    string Harness,
    string Version,
    string InstallDirectory,
    string EntryPoint,
    string NodeExecutable);

/// <summary>Итог установки: пути и признак «уже была установлена — npm не запускался».</summary>
public sealed record HarnessInstallResult(HarnessPaths Paths, bool AlreadyInstalled);
