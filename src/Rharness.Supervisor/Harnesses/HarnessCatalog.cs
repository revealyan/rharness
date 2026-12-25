namespace Rharness.Supervisor.Harnesses;

/// <summary>Харнес из нашего каталога: закреплённая версия и рецепт установки (в сборке 1 — npm).</summary>
public sealed record HarnessDefinition(
    string Name,
    string Title,
    string Version,
    string NpmPackageName,
    /// <summary>Точка входа относительно каталога установленной версии (путь в стиле Windows).</summary>
    string EntryPoint);

/// <summary>
/// Наш список поддерживаемых харнесов с закреплёнными версиями (АДР-005). Обновление — только нашим релизом:
/// меняем константу версии. В сборке 1 один харнес — Claude Code.
/// </summary>
public sealed class HarnessCatalog
{
    public const string ClaudeCodeName = "claude-code";

    public const string ClaudeCodeNpmPackage = "@anthropic-ai/claude-code";

    /// <summary>Закреплённая версия Claude Code в npm.</summary>
    public const string ClaudeCodeVersion = "2.1.354";

    /// <summary>cmd-обёртка, которую npm кладёт в .bin; запускается приватным Node.</summary>
    public const string ClaudeCodeEntryPoint = @"node_modules\.bin\claude.cmd";

    public static HarnessDefinition ClaudeCode { get; } = new(
        ClaudeCodeName,
        "Claude Code",
        ClaudeCodeVersion,
        ClaudeCodeNpmPackage,
        ClaudeCodeEntryPoint);

    private readonly HarnessDefinition[] all = [ClaudeCode];

    /// <summary>Все харнесы каталога.</summary>
    public IReadOnlyList<HarnessDefinition> All => all;

    /// <summary>Харнес по имени (без учёта регистра) или null — хост отвечает HARNESS_UNKNOWN.</summary>
    public HarnessDefinition? Find(string name) =>
        all.FirstOrDefault(h => string.Equals(h.Name, name, StringComparison.OrdinalIgnoreCase));
}
