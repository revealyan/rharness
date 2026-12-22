using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rharness.Protocol;

/// <summary>Вызов инструмента начался; <c>input</c> — JSON-объект аргументов.</summary>
[JsonDerivedType(typeof(ToolStartEvent), Kinds.ToolStart)]
public sealed record ToolStartEvent(string SessionId, long Seq, DateTime At, string ToolCallId, string Name, JsonElement Input) : SessionEvent(SessionId, Seq, At)
{
    /// <inheritdoc />
    public override string Kind => Kinds.ToolStart;
}

/// <summary>Инструмент закончился; <c>output</c> режется супервизором на 1 МБ с <c>truncated: true</c>, <c>exitCode</c> — для команд.</summary>
/// <param name="ExitCode">Код возврата команды.</param>
/// <param name="Truncated">true — вывод обрезан.</param>
[JsonDerivedType(typeof(ToolEndEvent), Kinds.ToolEnd)]
public sealed record ToolEndEvent(
    string SessionId,
    long Seq,
    DateTime At,
    string ToolCallId,
    string Output,
    bool IsError,
    int DurationMs,
    int? ExitCode = null,
    bool? Truncated = null) : SessionEvent(SessionId, Seq, At)
{
    /// <inheritdoc />
    public override string Kind => Kinds.ToolEnd;
}

/// <summary>Правка файла: unified diff строкой и счётчики ± (карточка «Изменения»); cap <c>fileEdit</c>.</summary>
[JsonDerivedType(typeof(FileEditEvent), Kinds.FileEdit)]
public sealed record FileEditEvent(
    string SessionId,
    long Seq,
    DateTime At,
    string ToolCallId,
    string Path,
    int AddLines,
    int DelLines,
    string Diff) : SessionEvent(SessionId, Seq, At)
{
    /// <inheritdoc />
    public override string Kind => Kinds.FileEdit;
}

/// <summary>Команда оболочки, которую выполняет харнес (нормализовано из Bash / shell / execute); cap <c>command</c>.</summary>
/// <param name="Cwd">Рабочая папка команды, если отличается от cwd сессии.</param>
[JsonDerivedType(typeof(CommandEvent), Kinds.Command)]
public sealed record CommandEvent(string SessionId, long Seq, DateTime At, string ToolCallId, string Command, string? Cwd = null) : SessionEvent(SessionId, Seq, At)
{
    /// <inheritdoc />
    public override string Kind => Kinds.Command;
}
