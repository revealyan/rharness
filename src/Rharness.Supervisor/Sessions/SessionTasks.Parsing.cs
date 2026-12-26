using System.Text.Json;
using System.Text.RegularExpressions;
using Rharness.Adapters;
using Rharness.Protocol;
using TaskStatus = Rharness.Protocol.TaskStatus;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Инструменты задач Claude Code и разбор их аргументов и результатов — стикер «Задачи» (features 3.4).
/// Форматы сверены живьём на 2.1.229 и по references-2/tasks-and-sessions.md:
/// <c>TodoWrite {todos:[{content, status, activeForm}]}</c> — весь список (старые модели; в 2.1.229 возвращается
/// только с <c>CLAUDE_CODE_ENABLE_TASKS=0</c>); <c>TaskCreate {subject, description?, activeForm?}</c> — id задачи
/// появляется только в тексте результата «Task #N created successfully: …» (структурированный <c>tool_use_result</c>
/// в событие не попадает); <c>TaskUpdate {taskId, status?, subject?, activeForm?}</c>; <c>TaskList</c>.
/// </summary>
internal static class SessionTaskTools
{
    public const string TodoWrite = "TodoWrite";

    public const string TaskCreate = "TaskCreate";

    public const string TaskUpdate = "TaskUpdate";

    public const string TaskList = "TaskList";

    /// <summary>Id созданной задачи — из текста <c>tool_result</c>.</summary>
    private static readonly Regex CreatedId = new(@"Task #(\d+)", RegexOptions.Compiled);

    public static bool IsTaskTool(string name) => name is TodoWrite or TaskCreate or TaskUpdate or TaskList;

    /// <summary><c>TodoWrite</c>: список целиком, id — номер строки (у харнеса id нет); null — аргументы не того вида.</summary>
    public static List<SessionTask>? ParseTodos(JsonElement input, DateTime at)
    {
        if (input.Get("todos") is not { ValueKind: JsonValueKind.Array } todos)
        {
            return null;
        }

        List<SessionTask> tasks = [];
        var index = 0;
        foreach (var item in todos.EnumerateArray())
        {
            index++;
            var content = item.String("content");
            if (string.IsNullOrEmpty(content))
            {
                continue;
            }

            tasks.Add(new SessionTask(index.ToString(), content, ParseStatus(item.String("status")) ?? TaskStatus.Pending, at, item.String("activeForm")));
        }

        return tasks;
    }

    /// <summary><c>TaskCreate</c>: что запомнить до результата — текст задачи (<c>subject</c>, иначе <c>description</c>) и подсказку.</summary>
    public static (string Content, string? ActiveForm)? ParseCreate(JsonElement input)
    {
        var content = input.String("subject") ?? input.String("description");
        return string.IsNullOrEmpty(content) ? null : (content, input.String("activeForm"));
    }

    /// <summary><c>taskId</c> — строка у харнеса, но модель может послать числом.</summary>
    public static string? ParseTaskId(JsonElement input) => input.Get("taskId") is { } id
        ? id.ValueKind == JsonValueKind.Number && id.TryGetInt32(out var number) ? number.ToString() : id.ValueKind == JsonValueKind.String ? id.GetString() : null
        : null;

    /// <summary><c>TaskUpdate</c>: status (включая <c>deleted</c>), новый текст, подсказка.</summary>
    public static (string? Status, string? Subject, string? ActiveForm) ParseUpdate(JsonElement input) =>
        (input.String("status"), input.String("subject"), input.String("activeForm"));

    public static TaskStatus? ParseStatus(string? status) => status switch
    {
        "pending" => TaskStatus.Pending,
        "in_progress" => TaskStatus.InProgress,
        "completed" => TaskStatus.Completed,
        _ => null,
    };

    /// <summary>Текст результата TaskCreate → id задачи; null — модель не дала текста вида «Task #N».</summary>
    public static string? CreatedTaskId(string output)
    {
        var match = CreatedId.Match(output);
        return match.Success ? match.Groups[1].Value : null;
    }

    /// <summary>
    /// Результат <c>TaskList</c>: если харнес вернул JSON (<c>{"tasks":[{id, subject, status, activeForm?}]}</c> или
    /// массив) — снимок списка; человекочитаемый текст (таблица) не разбираем — null.
    /// </summary>
    public static List<SessionTask>? ParseTaskList(string output, DateTime at)
    {
        var text = output.TrimStart();
        if (text.Length == 0 || text.Length > 64 * 1024 || text[0] is not ('{' or '['))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            var items = (root.ValueKind == JsonValueKind.Object ? root.Get("tasks") : root) is { ValueKind: JsonValueKind.Array } array
                ? array.EnumerateArray()
                : [];
            List<SessionTask> tasks = [];
            foreach (var item in items)
            {
                var id = item.String("id") ?? item.Int("id")?.ToString();
                var content = item.String("subject") ?? item.String("content");
                if (id is null || string.IsNullOrEmpty(content))
                {
                    continue;
                }

                tasks.Add(new SessionTask(id, content, ParseStatus(item.String("status")) ?? TaskStatus.Pending, at, item.String("activeForm")));
            }

            return tasks;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
