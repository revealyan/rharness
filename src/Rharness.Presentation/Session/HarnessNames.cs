namespace Rharness.Presentation.Session;

/// <summary>
/// Заголовки харнесов для чипа «Харнес» и меню: «claude» → «Claude Code», «codex» → «Codex»; неизвестный — как пришло.
/// Одно место для черновика (каталог R0.11b) и прикреплённой сессии (<c>SessionInfo.harness</c>), чтобы один и тот же
/// харнес назывался одинаково. Значение в спеке — имя (<c>claude</c>), заголовок — только показ.
/// </summary>
public static class HarnessNames
{
    public static string Title(string harness) => harness.ToLowerInvariant() switch
    {
        "claude" => "Claude Code",
        "codex" => "Codex",
        _ => harness,
    };
}
