namespace Rharness.Supervisor.Harnesses;

/// <summary>
/// Ставит харнес из каталога в <c>harnesses\&lt;имя&gt;\&lt;версия&gt;\</c> (АДР-005): приватный Node → npm install →
/// файл-маркер версии → указатель current. Успех — <see cref="HarnessInstallResult"/>; ошибка —
/// <see cref="HarnessInstallException"/> с причиной и хвостом вывода (последние 2 КБ).
/// </summary>
public sealed class HarnessInstaller(
    IFileSystem fileSystem,
    IProcessRunner runner,
    HarnessVersions versions,
    HarnessRuntime runtime)
{
    /// <summary>npm install на медленной линии идёт минутами — таймаут щедрый.</summary>
    public static readonly TimeSpan NpmTimeout = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Окружение npm и самого харнеса: версия закреплена — ни автообновлений, ни телеметрии, ни нотификатора.
    /// Прокси и прочее наследуются от супервизора (см. <see cref="ProcessRequest.EnvironmentVariables"/>).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string?> InstallEnvironment = new Dictionary<string, string?>
    {
        ["DISABLE_AUTOUPDATER"] = "1",
        ["DISABLE_TELEMETRY"] = "1",
        ["npm_config_update_notifier"] = "false",
    };

    private const int InstallPercent = 50;
    private const int ReadyPercent = 100;

    /// <summary>
    /// Устанавливает закреплённую версию харнеса и делает её текущей. Уже установлена — сразу «готово», без npm.
    /// Прогресс: шаги приватного Node (если его ещё нет) → InstallPackage → Ready.
    /// </summary>
    public async Task<HarnessInstallResult> InstallAsync(
        HarnessDefinition harness,
        IProgress<InstallProgress> progress,
        CancellationToken cancellationToken)
    {
        try
        {
            await runtime.EnsureInstalledAsync(progress, cancellationToken);
        }
        catch (HarnessInstallException ex)
        {
            throw ex.ForHarness(harness.Name);
        }

        var directory = versions.InstallDirectory(harness.Name, harness.Version);
        var alreadyInstalled = versions.IsInstalled(harness.Name, harness.Version);
        if (!alreadyInstalled)
        {
            progress.Report(new InstallProgress(
                InstallStep.InstallPackage, InstallPercent, $"npm install {harness.NpmPackageName}@{harness.Version}…"));
            fileSystem.DeleteDirectory(directory);
            fileSystem.CreateDirectory(directory);
            await RunNpmAsync(harness, directory, cancellationToken);
            versions.MarkInstalled(harness.Name, harness.Version);
        }

        versions.SetCurrent(harness.Name, harness.Version);
        var entryPoint = Path.Combine(directory, harness.EntryPoint);
        var status = alreadyInstalled ? "уже установлен" : "установлен";
        progress.Report(new InstallProgress(InstallStep.Ready, ReadyPercent, $"{harness.Title} {harness.Version} {status}"));
        return new HarnessInstallResult(
            new HarnessPaths(harness.Name, harness.Version, directory, entryPoint, runtime.NodeExecutable),
            alreadyInstalled);
    }

    /// <summary>Команда приватного npm: <c>node npm-cli.js install --prefix &lt;dir&gt; &lt;пакет&gt;@&lt;версия&gt;</c>.</summary>
    public IReadOnlyList<string> NpmArguments(HarnessDefinition harness, string directory) =>
    [
        runtime.NpmCliPath,
        "install",
        "--prefix",
        directory,
        $"{harness.NpmPackageName}@{harness.Version}",
    ];

    private async Task RunNpmAsync(HarnessDefinition harness, string directory, CancellationToken cancellationToken)
    {
        var request = new ProcessRequest(runtime.NodeExecutable, NpmArguments(harness, directory), directory, InstallEnvironment, NpmTimeout);
        var result = await runner.RunAsync(request, cancellationToken);
        if (!result.Success)
        {
            var reason = result.TimedOut
                ? $"npm install не завершился за {NpmTimeout.TotalMinutes:N0} мин и был остановлен"
                : $"npm install завершился с кодом {result.ExitCode}";
            throw new HarnessInstallException(harness.Name, $"{reason}.", HarnessInstallException.Tail(result.CombinedOutput));
        }

        var entryPoint = Path.Combine(directory, harness.EntryPoint);
        if (!fileSystem.FileExists(entryPoint))
        {
            throw new HarnessInstallException(harness.Name, $"npm install прошёл, но точка входа не найдена: {entryPoint}.");
        }
    }
}
