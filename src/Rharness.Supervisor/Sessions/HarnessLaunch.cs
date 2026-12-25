using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Как запустить харнес (docs/blocks.md, RunSpecBuilder): exe и аргументы до флагов машинного режима —
/// то, что станет <c>RunSpec.ExePath</c> и <c>RunSpec.Arguments</c>. Адаптер допишет свои флаги после.
/// </summary>
/// <param name="ExePath">Исполняемый файл: для npm-харнеса — приватный node, для нативного — сам exe.</param>
/// <param name="Arguments">Аргументы до флагов машинного режима: путь к cli.js пакета (у нативного exe — пусто).</param>
/// <param name="PathDirectory">Каталог, который ставится первым в PATH процесса (приватный Node — хукам и MCP-серверам
/// проекта); null — PATH не трогаем.</param>
public sealed record HarnessLaunch(string ExePath, IReadOnlyList<string> Arguments, string? PathDirectory = null)
{
    /// <summary>
    /// Изолированная установка (АДР-005): приватный <c>node.exe</c> запускает <c>node_modules\&lt;пакет&gt;\cli.js</c> —
    /// то же, что делает cmd-обёртка npm, но без cmd.exe в дереве процесса. null — харнес не установлен.
    /// </summary>
    public static HarnessLaunch? Installed(HarnessLocator locator, HarnessDefinition harness)
    {
        var paths = locator.Locate(harness);
        return paths is null ? null : new HarnessLaunch(paths.NodeExecutable, [CliJs(paths, harness)], Path.GetDirectoryName(paths.NodeExecutable));
    }

    /// <summary>Точка входа пакета в каталоге установки — та, которую вызывает <c>.bin\claude.cmd</c>.</summary>
    public static string CliJs(HarnessPaths paths, HarnessDefinition harness) =>
        Path.Combine(paths.InstallDirectory, "node_modules", harness.NpmPackageName, "cli.js");
}
