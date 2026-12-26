using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Storage;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Записи родного jsonl → наши события (R0.3b): реплика человека → <c>userMessage</c>; текст и размышление ассистента →
/// <c>textDelta</c> / <c>thinkingDelta</c> (целым куском — стриминга в файле нет); <c>tool_use</c> → <c>toolStart</c>
/// (+ <c>command</c> для Bash, + <c>fileEdit</c> после успешного Edit/Write — как адаптер Claude); <c>tool_result</c> →
/// <c>toolEnd</c> (длительность — от <c>tool_use</c> до результата, <c>exitCode</c> — из <c>toolUseResult</c>);
/// конец хода → <c>turnEnd</c> (ставится перед следующей репликой и в конце файла). Meta-записи, сводки компакции,
/// ветки сабагентов и служебные типы строк не переносятся. Время — из <c>timestamp</c> записей, <c>seq</c> — с 1.
/// </summary>
internal sealed class ForeignTranscriptMapper(string sessionId, string projectPath)
{
    private static readonly JsonElement EmptyInput = JsonDocument.Parse("{}").RootElement.Clone();

    private readonly Dictionary<string, ToolCall> _calls = [];
    private readonly List<SessionEvent> _events = [];
    private DateTime? _turnStartedAt;
    private DateTime? _lastAssistantAt;
    private bool _turnOpen;
    private long _seq;

    private sealed record ToolCall(string Name, JsonElement Input, DateTime At);

    public static List<SessionEvent> Map(string sessionId, string projectPath, IReadOnlyList<NativeRecord> records) =>
        new ForeignTranscriptMapper(sessionId, projectPath).Run(records);

    private List<SessionEvent> Run(IReadOnlyList<NativeRecord> records)
    {
        foreach (var record in records.Where(r => !r.IsSidechain))
        {
            switch (record.Type)
            {
                case NativeRecord.User when record.Message is not null:
                    OnUser(record);
                    break;
                case NativeRecord.Assistant when record.Message is not null:
                    OnAssistant(record);
                    break;
            }
        }

        CloseTurn();
        return _events;
    }

    private void OnUser(NativeRecord record)
    {
        var at = At(record);
        if (record.IsHumanMessage)
        {
            CloseTurn();
            Add(new UserMessageEvent(sessionId, ++_seq, at, record.HumanText!));
            _turnStartedAt = at;
        }

        foreach (var result in record.ToolResults)
        {
            if (result.ToolUseId is not { } id)
            {
                continue;
            }

            var call = _calls.GetValueOrDefault(id);
            var durationMs = call is null ? 0 : (int)Math.Clamp((at - call.At).TotalMilliseconds, 0, int.MaxValue);
            if (call is not null && !result.IsError)
            {
                EmitFileEdit(call, id, at);
            }

            Add(new ToolEndEvent(sessionId, ++_seq, at, id, result.Text ?? string.Empty, result.IsError, durationMs, call?.Name == "Bash" ? record.ExitCode : null));
        }
    }

    private void OnAssistant(NativeRecord record)
    {
        var at = At(record);
        foreach (var block in record.Message!.Blocks)
        {
            switch (block.Type)
            {
                case "thinking" when !string.IsNullOrEmpty(block.Text):
                    Add(new ThinkingDeltaEvent(sessionId, ++_seq, at, block.Text));
                    AssistantActivity(at);
                    break;
                case "text" when !string.IsNullOrEmpty(block.Text):
                    Add(new TextDeltaEvent(sessionId, ++_seq, at, block.Text));
                    AssistantActivity(at);
                    break;
                case "tool_use" when block.ToolUseId is not null && block.Name is not null:
                    OnToolUse(record, block, at);
                    AssistantActivity(at);
                    break;
            }
        }
    }

    private void OnToolUse(NativeRecord record, NativeBlock block, DateTime at)
    {
        var input = block.Input ?? EmptyInput;
        _calls[block.ToolUseId!] = new ToolCall(block.Name!, input, at);
        Add(new ToolStartEvent(sessionId, ++_seq, at, block.ToolUseId!, block.Name!, input.Clone()));
        if (block.Name == "Bash" && String(input, "command") is { } command)
        {
            var cwd = String(input, "cwd") is { } dir && !string.Equals(dir, record.Cwd ?? projectPath, StringComparison.OrdinalIgnoreCase) ? dir : null;
            Add(new CommandEvent(sessionId, ++_seq, at, block.ToolUseId!, command, cwd));
        }
    }

    private void EmitFileEdit(ToolCall call, string id, DateTime at)
    {
        if (String(call.Input, "file_path") is not { } file)
        {
            return;
        }

        var path = Relative(file);
        var diff = call.Name switch
        {
            "Edit" when String(call.Input, "old_string") is { } old && String(call.Input, "new_string") is { } replacement => LineDiff.Replace(path, old, replacement),
            "MultiEdit" => LineDiff.Hunks(path, Edits(call.Input)),
            "Write" when String(call.Input, "content") is { } content => LineDiff.Added(path, content),
            _ => null,
        };
        if (diff is not null)
        {
            Add(new FileEditEvent(sessionId, ++_seq, at, id, path, diff.AddLines, diff.DelLines, diff.Diff));
        }
    }

    private void AssistantActivity(DateTime at)
    {
        _lastAssistantAt = at;
        _turnOpen = true;
    }

    /// <summary>Конец хода: после последнего ответа ассистента — перед следующей репликой и в конце файла.</summary>
    private void CloseTurn()
    {
        if (!_turnOpen)
        {
            return;
        }

        var end = _lastAssistantAt ?? DateTime.UtcNow;
        var durationMs = (int)Math.Clamp((end - (_turnStartedAt ?? end)).TotalMilliseconds, 0, int.MaxValue);
        Add(new TurnEndEvent(sessionId, ++_seq, end, durationMs, StopReason.EndTurn));
        _turnOpen = false;
    }

    private void Add(SessionEvent evt) => _events.Add(evt);

    private DateTime At(NativeRecord record) => record.Timestamp ?? _lastAssistantAt ?? _turnStartedAt ?? DateTime.UtcNow;

    private string Relative(string file) =>
        projectPath.Length > 0 && file.StartsWith(projectPath, StringComparison.OrdinalIgnoreCase) ? file[projectPath.Length..].TrimStart('\\', '/') : file;

    private static string? String(JsonElement input, string name) =>
        input.ValueKind == JsonValueKind.Object && input.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static List<(string Old, string New)> Edits(JsonElement input) =>
        input.ValueKind == JsonValueKind.Object && input.TryGetProperty("edits", out var edits) && edits.ValueKind == JsonValueKind.Array
            ? edits.EnumerateArray().Select(e => (e.String("old_string") ?? string.Empty, e.String("new_string") ?? string.Empty)).ToList()
            : [];
}
