namespace Rharness.Adapters.Claude;

/// <summary>
/// Контекст, в котором мапперы разбирают сообщения одной сессии: состояние сессии, отправка кадра в stdin
/// (ответ на control-запрос, отложенный промпт), папка проекта — чтобы путь правки был относительным.
/// </summary>
internal sealed class ClaudeMapping(ClaudeSessionState state, Func<string, Task> sendAsync, string workingDirectory, string? prompt)
{
    public ClaudeSessionState State { get; } = state;

    /// <summary>Пишет одну JSON-строку в stdin харнеса (с переводом строки).</summary>
    public Func<string, Task> SendAsync { get; } = sendAsync;

    public string WorkingDirectory { get; } = workingDirectory;

    /// <summary>Первый ход из спеки: уходит в stdin один раз, когда харнес прислал init.</summary>
    public string? Prompt { get; set; } = prompt;
}
