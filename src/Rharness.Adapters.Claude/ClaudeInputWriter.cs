using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude;

/// <summary>
/// Запись реплик человека в stdin Claude Code (stream-json, R0.4): без вложений — <c>content</c> строкой
/// (<see cref="ClaudeFrames.UserMessage"/>); с вложениями — массив content-блоков в порядке сообщения: текст реплики,
/// затем на каждое вложение блок — картинка <c>{"type":"image","source":{"type":"base64","media_type","data"}}</c>
/// или текстовый блок <see cref="ClaudeAttachments.TextBlock"/>. Форма сверена живьём на 2.1.229: картинка с подписью
/// и картинка без текста — оба принимаются, ответ модели по содержимому картинки. Что харнес не примет —
/// <see cref="Check"/> до начала хода.
/// </summary>
internal static class ClaudeInputWriter
{
    /// <summary>Вложения, которые Claude Code не сможет принять: бинарный не-картинка → <c>unsupportedAttachment</c>.</summary>
    public static void Check(IReadOnlyList<Attachment>? attachments)
    {
        if (attachments is null)
        {
            return;
        }

        foreach (var attachment in attachments)
        {
            if (ClaudeAttachments.Classify(attachment) == AttachmentKind.Binary)
            {
                throw new HarnessAttachmentException(HarnessAttachmentException.Unsupported, attachment.Name, attachment.Mime);
            }
        }
    }

    public static string Build(UserInput input)
    {
        if (!input.HasAttachments)
        {
            return ClaudeFrames.UserMessage(input.Text);
        }

        return HarnessJson.Build(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("type", ClaudeProtocol.User);
            writer.WriteStartObject("message");
            writer.WriteString("role", "user");
            writer.WriteStartArray("content");
            if (input.Text.Length > 0)
            {
                Text(writer, input.Text);
            }

            foreach (var attachment in input.Attachments!)
            {
                if (ClaudeAttachments.Classify(attachment) == AttachmentKind.Image)
                {
                    Image(writer, attachment);
                }
                else
                {
                    Text(writer, ClaudeAttachments.TextBlock(attachment));
                }
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteEndObject();
        });
    }

    private static void Text(Utf8JsonWriter writer, string text)
    {
        writer.WriteStartObject();
        writer.WriteString("type", ClaudeProtocol.Text);
        writer.WriteString("text", text);
        writer.WriteEndObject();
    }

    private static void Image(Utf8JsonWriter writer, Attachment attachment)
    {
        writer.WriteStartObject();
        writer.WriteString("type", "image");
        writer.WriteStartObject("source");
        writer.WriteString("type", "base64");
        writer.WriteString("media_type", attachment.Mime.Trim().ToLowerInvariant());
        writer.WriteString("data", attachment.DataBase64 ?? string.Empty);
        writer.WriteEndObject();
        writer.WriteEndObject();
    }
}
