namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Имя сессии у нас (features 2.7: ai-title из stream-json не приходит — references-2/tasks-and-sessions.md §5;
/// фоновый микрозапрос имени — часть b). Пока: первая строка промпта, обрезанная до 60 символов, как в оболочке.
/// </summary>
public static class SessionTitles
{
    public const int MaxLength = 60;

    /// <summary>Ручное имя (<c>session/rename</c>): обрезаем до 200 символов — как <c>/rename</c> Claude Code.</summary>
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

    /// <summary>Ручное имя: без краёв, пустое не принимается, длинное режем.</summary>
    public static string Manual(string title)
    {
        var trimmed = title.Trim();
        return trimmed.Length <= MaxManualLength ? trimmed : trimmed[..MaxManualLength];
    }
}
