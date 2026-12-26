using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Спека запуска из (харнес, аккаунт, проект) — блок Processes, docs/blocks.md: exe и аргументы харнеса,
/// флаги машинного режима, env (унаследованное + база + материализация аккаунта), cwd = папка проекта.
/// Проверок не делает — их делает <see cref="SessionManager"/>; адаптер допишет свои флаги (Claude: <c>-p</c> и stream-json,
/// Codex: <c>app-server</c>). Часть настроек — только Claude Code (переменная задач, <c>--setting-sources</c>,
/// <c>--mcp-config</c>/<c>--add-dir</c> через <paramref name="extraArguments"/>); для Codex их нет — MCP и навыки
/// Codex настраиваются в config.toml (позже).
/// </summary>
public sealed class RunSpecBuilder(IEnvironmentProvider environment, Func<string, IReadOnlyList<string>>? extraArguments = null)
{
    /// <summary>Харнес закреплён — автообновление выключено (АДР-005); переменную понимают оба харнеса.</summary>
    public const string DisableAutoUpdaterVariable = "DISABLE_AUTOUPDATER";

    public const string PathVariable = "PATH";

    /// <summary>
    /// ? решение дочки (R0.6): <c>CLAUDE_CODE_ENABLE_TODO_TOOLS=1</c> — иначе Claude Code 2.1.229 даёт Task*-инструменты
    /// только старым моделям (claude-*-4-x и раньше), и стикер «Задачи» (features 3.4) остаётся пустым. Проверено живьём:
    /// с переменной в <c>init.tools</c> есть <c>TaskCreate/TaskUpdate/TaskList/TaskGet</c>; <c>TodoWrite</c> в 2.1.229 нет
    /// (возвращается только <c>CLAUDE_CODE_ENABLE_TASKS=0</c>). Откат — убрать константу.
    /// </summary>
    public const string EnableTodoToolsVariable = "CLAUDE_CODE_ENABLE_TODO_TOOLS";

    /// <summary>
    /// ? решение дочки: <c>--setting-sources project</c> — грузим только настройки проекта, без пользовательских.
    /// На машине владельца хук из пользовательских настроек Perimeter перехватывает запросы прав раньше
    /// <c>--permission-prompt-tool stdio</c>, и апрувы до оболочки не доходят. Цена: пользовательские хуки,
    /// агенты и MCP из ~/.claude/settings.json в сессии не действуют (настраиваются через rharness — сборка 2).
    /// Откат — убрать константу. Идёт до <c>-p</c>: адаптер ставит базовые аргументы перед флагами машинного режима.
    /// </summary>
    public static readonly string[] ClaudeMachineModeArguments = ["--setting-sources", "project"];

    /// <param name="resumeId">Id сессии харнеса для продолжения (из init прошлой сессии); null — новая сессия.</param>
    public RunSpec Build(
        string sessionId,
        SessionStartParams parms,
        HarnessLaunch launch,
        IReadOnlyDictionary<string, string?> accountEnvironment,
        string? resumeId = null)
    {
        var isClaude = string.Equals(parms.Harness, HarnessCatalog.ClaudeCodeName, StringComparison.OrdinalIgnoreCase);
        var env = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            [DisableAutoUpdaterVariable] = "1",
        };
        if (isClaude)
        {
            env[EnableTodoToolsVariable] = "1";
        }

        if (launch.PathDirectory is { } nodeDirectory)
        {
            var inherited = environment.GetEnvironmentVariable(PathVariable);
            env[PathVariable] = inherited is null ? nodeDirectory : nodeDirectory + Path.PathSeparator + inherited;
        }

        // материализация аккаунта — последней: она может убрать переменную (null), которую задали раньше
        foreach (var (name, value) in accountEnvironment)
        {
            env[name] = value;
        }

        // базовые аргументы: у Claude до -p идут --setting-sources и --mcp-config / --add-dir (R0.8b); у Codex — ничего до app-server
        List<string> arguments = [.. launch.Arguments];
        if (isClaude)
        {
            arguments.AddRange(ClaudeMachineModeArguments);
            arguments.AddRange(extraArguments?.Invoke(parms.Harness) ?? []);
        }
        return new RunSpec(
            sessionId,
            launch.ExePath,
            arguments,
            parms.ProjectPath,
            env,
            parms.Prompt,
            parms.Model,
            parms.PermissionMode,
            resumeId,
            parms.Attachments);
    }
}
