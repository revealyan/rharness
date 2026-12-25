using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Rharness.Protocol;

namespace Rharness.Supervisor.Storage;

/// <summary>Блок <c>message.content</c> записи родного jsonl: <c>text</c> · <c>thinking</c> · <c>tool_use</c> · <c>mcp_tool_use</c> · <c>tool_result</c>.</summary>
/// <param name="Text">Текст блока (<c>text</c>, <c>thinking</c>); для <c>tool_result</c> — результат строкой (массив текстов склеен).</param>
/// <param name="Input">Аргументы <c>tool_use</c> (объект; у <c>mcp_tool_use</c> строка аргументов обёрнута в <c>{"input": …}</c>).</param>
public sealed record NativeBlock(string Type, string? Text, string? ToolUseId, string? Name, JsonElement? Input, bool IsError);

/// <summary>Сообщение <c>user</c>/<c>assistant</c>: <c>content</c> строкой или массивом блоков.</summary>
public sealed record NativeMessage(string Role, string? Model, string? Text, IReadOnlyList<NativeBlock> Blocks);

/// <summary>
/// Одна строка родного jsonl Claude Code (references-2/tasks-and-sessions.md §2) — только то, что нужно для списка
/// чужих сессий и импорта. Остальные типы строк (<c>attachment</c>, <c>api-request</c>, <c>file-history-snapshot</c>…)
/// читаются как запись с <see cref="Type"/> и без сообщения.
/// </summary>
/// <param name="Title">Для <c>custom-title</c> / <c>ai-title</c> / <c>summary</c> — имя сессии.</param>
/// <param name="Uuid">Id записи (<c>uuid</c>) — склейка головы и хвоста без дублей.</param>
public sealed partial record NativeRecord(
    string Type,
    DateTime? Timestamp,
    string? SessionId,
    string? Cwd,
    string? Version,
    string? GitBranch,
    bool IsSidechain,
    bool IsMeta,
    bool IsCompactSummary,
    string? AgentId,
    string? Title,
    NativeMessage? Message,
    string? Uuid = null)
{
    /// <summary>Известные типы строк: сообщения человека и ассистента, служебные записи с именем.</summary>
    public const string User = "user";

    public const string Assistant = "assistant";

    public const string CustomTitle = "custom-title";

    public const string AiTitle = "ai-title";

    public const string Summary = "summary";

    /// <summary>Запись основной ветки диалога (не сабагент) с сообщением.</summary>
    public bool IsDialog => !IsSidechain && Message is not null && Type is User or Assistant;

    /// <summary>Реплика человека: <c>user</c> не meta, не сводка компакции, не результат инструмента; текст непуст.</summary>
    public bool IsHumanMessage => Type == User && !IsSidechain && !IsMeta && !IsCompactSummary && Message is { Role: User } && HumanText is not null;

    /// <summary>Текст реплики: content строкой (slash-команда — её имя) или склейка текстовых блоков.</summary>
    public string? HumanText
    {
        get
        {
            if (Message is null)
            {
                return null;
            }

            if (Message.Text is { } text)
            {
                return SlashCommand().Match(text) is { Success: true } m ? m.Groups["cmd"].Value : Clean(text);
            }

            var parts = Message.Blocks.Where(b => b.Type == "text" && b.Text is not null).Select(b => b.Text!).ToArray();
            return parts.Length == 0 ? null : Clean(string.Join('\n', parts));
        }
    }

    /// <summary>Блоки результата инструмента в записи <c>user</c> (сообщение человека после них не рисуется).</summary>
    public IReadOnlyList<NativeBlock> ToolResults => Message?.Blocks.Where(b => b.Type == "tool_result").ToArray() ?? [];

    /// <summary><c>&lt;command-name&gt;/usage&lt;/command-name&gt;…</c> — как Claude Code хранит slash-команду в записи человека.</summary>
    [GeneratedRegex(@"^\s*<command-name>(?<cmd>[^<]+)</command-name>", RegexOptions.CultureInvariant)]
    private static partial Regex SlashCommand();

    private static string Clean(string text) => text.Trim();
}

/// <summary>Разбор одной строки; null — строка не JSON, не объект или без <c>type</c> (счётчик <c>skippedLines</c>).</summary>
public static partial class ClaudeNativeRecord
{
    public static NativeRecord? Parse(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(line);
            if (document.RootElement.ValueKind != JsonValueKind.Object || document.RootElement.String("type") is not { } type)
            {
                return null;
            }

            var root = document.RootElement;
            return new NativeRecord(
                type,
                root.String("timestamp") is { } stamp && DateTime.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at : null,
                root.String("sessionId"),
                root.String("cwd"),
                root.String("version"),
                root.String("gitBranch"),
                root.Bool("isSidechain") ?? false,
                root.Bool("isMeta") ?? false,
                root.Bool("isCompactSummary") ?? false,
                root.String("agentId"),
                root.String("customTitle") ?? root.String("aiTitle") ?? root.String("summary"),
                ReadMessage(root.Get("message")),
                root.String("uuid"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static NativeMessage? ReadMessage(JsonElement message)
    {
        if (message.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var content = message.Get("content");
        if (content.ValueKind == JsonValueKind.String)
        {
            return new NativeMessage(message.String("role") ?? string.Empty, message.String("model"), content.GetString(), []);
        }

        if (content.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        List<NativeBlock> blocks = [];
        foreach (var block in content.EnumerateArray())
        {
            if (ReadBlock(block) is { } parsed)
            {
                blocks.Add(parsed);
            }
        }

        return new NativeMessage(message.String("role") ?? string.Empty, message.String("model"), null, blocks);
    }

    private static NativeBlock? ReadBlock(JsonElement block)
    {
        var type = block.String("type");
        switch (type)
        {
            case "text" or "thinking":
                return new NativeBlock(type, block.String(type == "text" ? "text" : "thinking"), null, null, null, false);
            case "tool_use":
                return new NativeBlock(type, null, block.String("id"), block.String("name"), Input(block.Get("input")), false);
            case "mcp_tool_use":
                return new NativeBlock("tool_use", null, block.String("id"), block.String("name"), Input(block.Get("input")), false);
            case "tool_result":
                return new NativeBlock(type, ResultText(block.Get("content")), block.String("tool_use_id"), null, null, block.Bool("is_error") ?? false);
            default:
                return null; // image и прочее — не рисуем
        }
    }

    /// <summary>Аргументы инструмента: объект как есть; строка (mcp_tool_use) и «не объект» — обёрнуты в <c>{"input": …}</c>.</summary>
    private static JsonElement? Input(JsonElement input)
    {
        if (input.ValueKind == JsonValueKind.Object)
        {
            return input.Clone();
        }

        if (input.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return null;
        }

        return JsonSerializer.SerializeToElement(new JsonObject { ["input"] = JsonNode.Parse(input.GetRawText()) }, ProtocolJson.Wire.JsonObject);
    }

    /// <summary>Результат инструмента: строка или массив <c>{type:"text"}</c> — склеенный текст.</summary>
    private static string? ResultText(JsonElement content) =>
        content.ValueKind switch
        {
            JsonValueKind.String => content.GetString(),
            JsonValueKind.Array => string.Join('\n', content.EnumerateArray().Select(e => e.String("text")).Where(t => t is not null)),
            _ => null,
        };
}

internal static class NativeJson
{
    public static string? String(this JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public static bool? Bool(this JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;

    public static JsonElement Get(this JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;
}
