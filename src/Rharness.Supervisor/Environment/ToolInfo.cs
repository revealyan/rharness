namespace Rharness.Supervisor.Env;

/// <summary>
/// Инструмент из списка features 3.1: как спросить версию, что он даёт (3.2) и как поставить (3.3).
/// Тексты — на стороне супервизора (docs/protocol.md, env/detect).
/// </summary>
public sealed record ToolDefinition(string Name, IReadOnlyList<string> VersionArguments, string Purpose, string? InstallHint = null);

/// <summary>Результат обнаружения одного инструмента: найден ли в PATH, версия, полный путь, «что даёт».</summary>
public sealed record ToolInfo(
    string Name,
    bool Found,
    string? Version,
    string? Path,
    string Purpose,
    string? InstallHint = null);
