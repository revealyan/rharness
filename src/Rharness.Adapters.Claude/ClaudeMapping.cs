namespace Rharness.Adapters.Claude;

/// <summary>
/// Контекст, в котором мапперы разбирают сообщения одной сессии: состояние сессии, отправка кадра в stdin
/// (ответ на control-запрос), папка проекта — чтобы путь правки был относительным.
/// </summary>
internal sealed class ClaudeMapping(ClaudeSessionState state, Func<string, Task> sendAsync, string workingDirectory)
{
    public ClaudeSessionState State { get; } = state;

    /// <summary>Пишет одну JSON-строку в stdin харнеса (с переводом строки).</summary>
    public Func<string, Task> SendAsync { get; } = sendAsync;

    public string WorkingDirectory { get; } = workingDirectory;
}
