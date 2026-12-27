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
/// меняем константу версии. Два харнеса: Claude Code и Codex (R0.11a, АДР-007).
/// </summary>
public sealed class HarnessCatalog
{
    public const string ClaudeCodeName = "claude";

    public const string ClaudeCodeNpmPackage = "@anthropic-ai/claude-code";

    /// <summary>Закреплённая версия Claude Code в npm.</summary>
    public const string ClaudeCodeVersion = "2.1.354";

    /// <summary>cmd-обёртка, которую npm кладёт в .bin; запускается приватным Node.</summary>
    public const string ClaudeCodeEntryPoint = @"node_modules\.bin\claude.cmd";

    public const string CodexName = "codex";

    public const string CodexNpmPackage = "@openai/codex";

    /// <summary>
    /// Закреплённая версия Codex CLI в npm (R0.11a; `npm view @openai/codex version` на 2026-12-26 — 0.180.0,
    /// стабильный тег; alpha-сборки 0.181.0 не берём). Нативный бинарник приходит платформенным пакетом
    /// <c>@openai/codex-win32-x64</c> (optionalDependencies), <c>bin/codex.js</c> — лаунчер, который его находит.
    /// </summary>
    public const string CodexVersion = "0.180.0";

    /// <summary>cmd-обёртка npm — маркер установки (адаптер запускает лаунчер из package.json «bin», не её).</summary>
    public const string CodexEntryPoint = @"node_modules\.bin\codex.cmd";

    public static HarnessDefinition ClaudeCode { get; } = new(
        ClaudeCodeName,
        "Claude Code",
        ClaudeCodeVersion,
        ClaudeCodeNpmPackage,
        ClaudeCodeEntryPoint);

    public static HarnessDefinition Codex { get; } = new(
        CodexName,
        "Codex",
        CodexVersion,
        CodexNpmPackage,
        CodexEntryPoint);

    private readonly HarnessDefinition[] all = [ClaudeCode, Codex];

    /// <summary>Все харнесы каталога.</summary>
    public IReadOnlyList<HarnessDefinition> All => all;

    /// <summary>Харнес по имени (без учёта регистра) или null — хост отвечает HARNESS_UNKNOWN.</summary>
    public HarnessDefinition? Find(string name) =>
        all.FirstOrDefault(h => string.Equals(h.Name, name, StringComparison.OrdinalIgnoreCase));
}
