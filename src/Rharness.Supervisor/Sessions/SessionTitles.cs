namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Имя сессии у нас (features 2.7: ai-title из stream-json не приходит — references-2/tasks-and-sessions.md §5).
/// Первая строка промпта, обрезанная до 60 символов, — пока модель не предложила своё (<see cref="FromAi"/>, R0.5c);
/// ручное — до 200, как <c>/rename</c> Claude Code.
/// </summary>
public static class SessionTitles
{
    public const int MaxLength = 60;

    /// <summary>Ручное имя (<c>session/rename</c>): обрезываем до 200 символов — как <c>/rename</c> Claude Code.</summary>
    public const int MaxManualLength = 200;

    public static string? FromPrompt(string? prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt))
        {
            return null;
        }

        var line = prompt.Split('\n')[0].Trim();
        return line.Length <= MaxLength ? line : line[..MaxLength] + "…";
    }

    /// <summary>
    /// Имя от модели: одна строка, без кавычек-обёртки и точки в конце, до <see cref="MaxLength"/>; пусто или одна
    /// «Сессия» — null (остаётся имя из промпта). Многословие не караем — модель просили ≤ 6 слов, но врать не стали бы.
    /// </summary>
    public static string? FromAi(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var line = text.Split('\n')[0].Trim().TrimEnd('.', '!', ';', ' ');
        line = line.Length >= 2 && ((line[0] == '"' && line[^1] == '"') || (line[0] == '«' && line[^1] == '»') || (line[0] == '\'' && line[^1] == '\''))
            ? line[1..^1].Trim().TrimEnd('.', '!', ';', ' ')
            : line;
        if (line.Length == 0 || line.Equals("Сессия", StringComparison.OrdinalIgnoreCase) || line.Equals("Session", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return line.Length <= MaxLength ? line : line[..MaxLength] + "…";
    }

    /// <summary>Ручное имя: без краёв, пустое не принимается, длинное режем.</summary>
    public static string Manual(string title)
    {
        var trimmed = title.Trim();
        return trimmed.Length <= MaxManualLength ? trimmed : trimmed[..MaxManualLength];
    }
}
