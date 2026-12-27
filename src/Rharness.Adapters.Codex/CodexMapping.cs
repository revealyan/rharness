using Rharness.Adapters;

namespace Rharness.Adapters.Codex;

/// <summary>
/// Контекст, в котором мапперы разбирают сообщения одной сессии: состояние, отправка кадра в stdin (ответ на запрос
/// прав, первый промпт после ответа thread/start), папка проекта — чтобы путь правки был относительным.
/// </summary>
internal sealed class CodexMapping(CodexSessionState state, Func<string, Task> sendAsync, Func<long> nextId, string workingDirectory)
{
    public CodexSessionState State { get; } = state;

    /// <summary>Пишет одну JSON-строку в stdin харнеса (с переводом строки).</summary>
    public Func<string, Task> SendAsync { get; } = sendAsync;

    /// <summary>Id для запроса, который мапперу нужно отправить самому (первый ход после ответа thread/start).</summary>
    public Func<long> NextId { get; } = nextId;

    public string WorkingDirectory { get; } = workingDirectory;

    /// <summary>Промпт спеки запуска: уходит ходом, когда придёт id нити (один раз).</summary>
    public UserInput? FirstInput { get; set; }
}
