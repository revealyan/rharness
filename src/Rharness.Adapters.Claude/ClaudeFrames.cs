using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude;

/// <summary>
/// Кадры, которые адаптер пишет в stdin харнеса (ввод stream-json, одна строка — одно сообщение).
/// Формы сверены живой пробой CLI 2.1.229 и docs/protocol.md, раздел 8.
/// </summary>
internal static class ClaudeFrames
{
    /// <summary>Сообщение пользователя — новый ход: <c>{"type":"user","message":{"role":"user","content":"…"}}</c>.</summary>
    public static string UserMessage(string text) => HarnessJson.Build(writer =>
    {
        writer.WriteStartObject();
        writer.WriteString("type", ClaudeProtocol.User);
        writer.WriteStartObject("message");
        writer.WriteString("role", "user");
        writer.WriteString("content", text);
        writer.WriteEndObject();
        writer.WriteEndObject();
    });

    /// <summary>
    /// Ответ на <c>can_use_tool</c>: allow / allowForSession / allowAlways → <c>behavior: "allow"</c> с исходными
    /// аргументами (память «в этой сессии больше не спрашиваем» — у супервизора), deny → <c>behavior: "deny"</c>
    /// с сообщением, которое модель увидит как результат инструмента.
    /// </summary>
    public static string ControlResponse(string requestId, ApprovalDecision decision, JsonElement input, string denyMessage)
    {
        var allow = decision != ApprovalDecision.Deny;
        return HarnessJson.Build(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("type", ClaudeProtocol.ControlResponse);
            writer.WriteStartObject("response");
            writer.WriteString("subtype", ClaudeProtocol.Success);
            writer.WriteString("request_id", requestId);
            writer.WriteStartObject("response");
            writer.WriteString("behavior", allow ? "allow" : "deny");
            if (allow)
            {
                writer.WriteRaw("updated_input", input);
            }
            else
            {
                writer.WriteString("message", denyMessage);
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteEndObject();
        });
    }

    /// <summary>Запрос прерывания хода: <c>{"type":"control_request","request_id":…,"request":{"subtype":"interrupt"}}</c>.</summary>
    public static string InterruptRequest(string requestId) => HarnessJson.Build(writer =>
    {
        writer.WriteStartObject();
        writer.WriteString("type", ClaudeProtocol.ControlRequest);
        writer.WriteString("request_id", requestId);
        writer.WriteStartObject("request");
        writer.WriteString("subtype", ClaudeProtocol.Interrupt);
        writer.WriteEndObject();
        writer.WriteEndObject();
    });

    /// <summary>Пустой успешный ответ на control-запрос харнеса (например, его interrupt) — форма как у ответа CLI на наш interrupt.</summary>
    public static string ControlAck(string requestId) => HarnessJson.Build(writer =>
    {
        writer.WriteStartObject();
        writer.WriteString("type", ClaudeProtocol.ControlResponse);
        writer.WriteStartObject("response");
        writer.WriteString("subtype", ClaudeProtocol.Success);
        writer.WriteString("request_id", requestId);
        writer.WriteStartObject("response");
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.WriteEndObject();
    });

    /// <summary>Ответ ошибкой на чужой control-запрос, который адаптер не понимает, — чтобы харнес не ждал вечно.</summary>
    public static string ControlError(string requestId, string message) => HarnessJson.Build(writer =>
    {
        writer.WriteStartObject();
        writer.WriteString("type", ClaudeProtocol.ControlResponse);
        writer.WriteStartObject("response");
        writer.WriteString("subtype", "error");
        writer.WriteString("request_id", requestId);
        writer.WriteString("error", message);
        writer.WriteEndObject();
        writer.WriteEndObject();
    });
}
