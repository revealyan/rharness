using Rharness.Adapters;

namespace Rharness.Adapters.Codex;

/// <summary>
/// Аргументы машинного режима Codex app-server (АДР-007): базовые аргументы спеки (для npm-установки —
/// <c>bin/codex.js</c> из package.json «bin»), затем подкоманда <c>app-server</c>. Транспорт — stdio по умолчанию
/// (<c>--listen stdio://</c>), флаг не нужен. Модель, права и cwd уходят в <c>thread/start</c>, не в командную строку:
/// app-server держит несколько нитей, каждая со своей политикой.
/// </summary>
public static class CodexCommandLine
{
    public const string AppServer = "app-server";

    public static IReadOnlyList<string> Build(IReadOnlyList<string> baseArguments)
    {
        List<string> args = new(baseArguments.Count + 1);
        args.AddRange(baseArguments);
        args.Add(AppServer);
        return args;
    }
}
