using System.Text.Json;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Sessions;

/// <summary>Точка входа пакета из <c>package.json</c> «bin»: нативный exe запускается сам, js-лаунчер — приватным node.</summary>
public sealed record PackageBin(string Path, bool Native);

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
        return paths is null ? null : ForPaths(paths, harness);
    }

    /// <summary>
    /// По путям установки: node + <c>cli.js</c>; если <c>cli.js</c> в пакете нет, а <c>package.json</c> «bin» указывает на файл
    /// внутри пакета — это либо нативный exe (Claude Code с 2.1.3xx кладёт <c>bin/claude.exe</c>; запускаем напрямую), либо
    /// js-лаунчер (Codex: <c>bin/codex.js</c> находит нативный бинарник платформенного пакета; запускаем приватным node).
    /// PATH с приватным Node — всегда (хуки и MCP-серверы проекта зовут node). Ни того, ни другого на диске нет — как раньше
    /// (node + cli.js): каталоги тестов виртуальные.
    /// </summary>
    public static HarnessLaunch ForPaths(HarnessPaths paths, HarnessDefinition harness)
    {
        var nodeDirectory = Path.GetDirectoryName(paths.NodeExecutable);
        var cliJs = CliJs(paths, harness);
        if (File.Exists(cliJs))
        {
            return new HarnessLaunch(paths.NodeExecutable, [cliJs], nodeDirectory);
        }

        return PackageBin(paths, harness) switch
        {
            { Native: true } bin => new HarnessLaunch(bin.Path, [], nodeDirectory),
            { } bin => new HarnessLaunch(paths.NodeExecutable, [bin.Path], nodeDirectory),
            _ => new HarnessLaunch(paths.NodeExecutable, [cliJs], nodeDirectory),
        };
    }

    /// <summary>Точка входа пакета в каталоге установки — та, которую вызывает <c>.bin\claude.cmd</c>.</summary>
    public static string CliJs(HarnessPaths paths, HarnessDefinition harness) =>
        Path.Combine(paths.InstallDirectory, "node_modules", harness.NpmPackageName, "cli.js");

    /// <summary>
    /// Точка входа из <c>package.json</c> (<c>"bin"</c> — объект «имя → относительный путь» или строка), если файл существует:
    /// <c>.exe</c> — нативный (<see cref="PackageBin.Native"/>), <c>.js/.mjs/.cjs</c> — скрипт для node; прочее и путь
    /// за пределами пакета — null.
    /// </summary>
    public static PackageBin? PackageBin(HarnessPaths paths, HarnessDefinition harness)
    {
        // имя пакета со scope содержит «/» — нормализуем, иначе сравнение префикса с кандидатом из GetFullPath не сходится
        var packageDirectory = Path.GetFullPath(Path.Combine(paths.InstallDirectory, "node_modules", harness.NpmPackageName));
        var manifest = Path.Combine(packageDirectory, "package.json");
        if (!File.Exists(manifest))
        {
            return null;
        }

        string? relative;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(manifest));
            var bin = document.RootElement.GetProperty("bin");
            relative = bin.ValueKind == JsonValueKind.String
                ? bin.GetString()
                : bin.EnumerateObject().Select(property => property.Value.GetString()).FirstOrDefault(path => path is not null);
        }
        catch (Exception e) when (e is JsonException or IOException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(relative))
        {
            return null;
        }

        var candidate = Path.GetFullPath(Path.Combine(packageDirectory, relative));
        if (!candidate.StartsWith(packageDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(candidate))
        {
            return null;
        }

        var extension = Path.GetExtension(candidate).ToLowerInvariant();
        return extension switch
        {
            ".exe" => new PackageBin(candidate, Native: true),
            ".js" or ".mjs" or ".cjs" => new PackageBin(candidate, Native: false),
            _ => null,
        };
    }

    /// <summary>Нативный exe пакета по <c>package.json</c> (<c>bin/claude.exe</c>) или null — для тех, кому нужен только он.</summary>
    public static string? NativeExecutable(HarnessPaths paths, HarnessDefinition harness) =>
        PackageBin(paths, harness) is { Native: true } bin ? bin.Path : null;
}
