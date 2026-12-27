using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Codex;

/// <summary>
/// Кадры, которые адаптер пишет в stdin app-server: запросы <c>{"id","method","params"}</c> и уведомление <c>initialized</c>
/// (поля «jsonrpc» на проводе нет — АДР-007). Ответ на запрос прав — результат <c>{"decision": …}</c> с тем же id;
/// чужой запрос (tool/requestUserInput — экспериментальный) — ошибкой, чтобы харнес не ждал вечно.
/// </summary>
internal static class CodexFrames
{
    public static string Request(long id, string method, Action<Utf8JsonWriter> parameters) => HarnessJson.Build(writer =>
    {
        writer.WriteStartObject();
        writer.WriteNumber("id", id);
        writer.WriteString("method", method);
        writer.WritePropertyName("params");
        writer.WriteStartObject();
        parameters(writer);
        writer.WriteEndObject();
        writer.WriteEndObject();
    });

    public static string Notification(string method) => HarnessJson.Build(writer =>
    {
        writer.WriteStartObject();
        writer.WriteString("method", method);
        writer.WriteStartObject("params");
        writer.WriteEndObject();
        writer.WriteEndObject();
    });

    /// <summary><c>initialize</c>: имя клиента — для журналов соответствия OpenAI; experimentalApi не включаем (стабильная поверхность).</summary>
    public static string Initialize(long id, string clientVersion) => Request(id, CodexProtocol.Initialize, writer =>
    {
        writer.WriteStartObject("clientInfo");
        writer.WriteString("name", CodexProtocol.ClientName);
        writer.WriteString("title", "rharness");
        writer.WriteString("version", clientVersion);
        writer.WriteEndObject();
    });

    /// <summary><c>thread/start</c>: нить с моделью, cwd и политикой прав; ответ даст id нити и фактическую политику.</summary>
    public static string ThreadStart(long id, RunSpec spec, CodexPolicy policy) => Request(id, CodexProtocol.ThreadStart, writer =>
    {
        writer.WriteString("cwd", spec.WorkingDirectory);
        writer.WriteString("approvalPolicy", policy.ApprovalPolicy);
        writer.WriteString("sandbox", policy.Sandbox);
        if (spec.Model is { } model)
        {
            writer.WriteString("model", model);
        }
    });

    /// <summary><c>thread/resume</c>: продолжить нить по id — с той же политикой, что и новую (иначе берётся из config.toml).</summary>
    public static string ThreadResume(long id, string threadId, RunSpec spec, CodexPolicy policy) => Request(id, CodexProtocol.ThreadResume, writer =>
    {
        writer.WriteString("threadId", threadId);
        writer.WriteString("cwd", spec.WorkingDirectory);
        writer.WriteString("approvalPolicy", policy.ApprovalPolicy);
        writer.WriteString("sandbox", policy.Sandbox);
        if (spec.Model is { } model)
        {
            writer.WriteString("model", model);
        }
    });

    /// <summary><c>turn/start</c>: ход с вводом человека — текст и картинки (R0.4), как элементы UserInput.</summary>
    public static string TurnStart(long id, string threadId, UserInput input) => Request(id, CodexProtocol.TurnStart, writer =>
    {
        writer.WriteString("threadId", threadId);
        writer.WritePropertyName("input");
        writer.WriteStartArray();
        if (input.Text.Length > 0)
        {
            Text(writer, input.Text);
        }

        foreach (var attachment in input.Attachments ?? [])
        {
            CodexAttachments.Write(writer, attachment);
        }

        writer.WriteEndArray();
    });

    /// <summary><c>turn/interrupt</c>: нить и активный ход; после успеха придёт turn/completed со статусом interrupted.</summary>
    public static string TurnInterrupt(long id, string threadId, string turnId) => Request(id, CodexProtocol.TurnInterrupt, writer =>
    {
        writer.WriteString("threadId", threadId);
        writer.WriteString("turnId", turnId);
    });

    /// <summary>Решение человека: allow/allowForSession/allowAlways → accept / acceptForSession (память «больше не спрашиваем» — у супервизора), deny → decline.</summary>
    public static string ApprovalResponse(JsonElement requestId, ApprovalDecision decision)
    {
        var value = decision switch
        {
            ApprovalDecision.AllowForSession or ApprovalDecision.AllowAlways => CodexProtocol.AcceptForSession,
            ApprovalDecision.Deny => CodexProtocol.Decline,
            _ => CodexProtocol.Accept,
        };
        return HarnessJson.Build(writer =>
        {
            writer.WriteStartObject();
            writer.WriteRaw("id", requestId);
            writer.WriteStartObject("result");
            writer.WriteString("decision", value);
            writer.WriteEndObject();
            writer.WriteEndObject();
        });
    }

    /// <summary>Ошибка на чужой входящий запрос (экспериментальный, нам не нужный) — по коду JSON-RPC -32601.</summary>
    public static string ErrorResponse(JsonElement requestId, string message) => HarnessJson.Build(writer =>
    {
        writer.WriteStartObject();
        writer.WriteRaw("id", requestId);
        writer.WriteStartObject("error");
        writer.WriteNumber("code", -32601);
        writer.WriteString("message", message);
        writer.WriteEndObject();
        writer.WriteEndObject();
    });

    private static void Text(Utf8JsonWriter writer, string text)
    {
        writer.WriteStartObject();
        writer.WriteString("type", "text");
        writer.WriteString("text", text);
        writer.WriteStartArray("text_elements");
        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}
