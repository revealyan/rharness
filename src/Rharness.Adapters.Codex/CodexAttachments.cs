using System.Text;
using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Codex;

/// <summary>
/// Вложения для Codex app-server (R0.4): UserInput принимает <c>text</c>, <c>image</c> (inline data-URL) и <c>localImage</c>.
/// Картинки png/jpeg/gif/webp уходят элементом <c>image</c> с <c>data:&lt;mime&gt;;base64,…</c>; текстовые файлы — элементом
/// <c>text</c> «Файл &lt;имя&gt;:» с содержимым (UTF-8, UTF-16 по BOM; режется до 1 МБ символов); бинарное не-картинка
/// харнесу не передать → <see cref="HarnessAttachmentException"/> до начала хода. Правило классификации — как у адаптера
/// Claude (mime, расширение, содержимое), но своя копия: адаптеры харнесов не ссылаются друг на друга (арх-тест).
/// </summary>
internal static class CodexAttachments
{
    public const int MaxTextChars = TextLimits.MaxToolOutputChars;

    private const int SniffBytes = 8192;

    private static readonly HashSet<string> ImageMimes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/png", "image/jpeg", "image/jpg", "image/gif", "image/webp",
    };

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".markdown", ".rst", ".text", ".log", ".csv", ".tsv", ".json", ".xml", ".yaml", ".yml", ".toml", ".ini", ".cfg",
        ".env", ".cs", ".csproj", ".fs", ".js", ".jsx", ".ts", ".tsx", ".py", ".rb", ".php", ".java", ".kt", ".go", ".rs", ".c", ".h",
        ".cpp", ".hpp", ".swift", ".sh", ".bash", ".ps1", ".sql", ".html", ".htm", ".css", ".svg", ".axaml", ".xaml", ".props", ".sln",
        ".slnx", ".lua", ".pl", ".r", ".dart", ".ex", ".exs", ".clj", ".proto", ".tf", ".lock", ".gitignore", ".dockerfile",
    };

    public static bool IsImage(Attachment attachment) => ImageMimes.Contains(attachment.Mime.Trim());

    /// <summary>Вложения, которые Codex не примет: бинарный не-картинка → <c>unsupportedAttachment</c>; без данных → <c>invalidData</c>.</summary>
    public static void Check(IReadOnlyList<Attachment>? attachments)
    {
        if (attachments is null)
        {
            return;
        }

        foreach (var attachment in attachments)
        {
            if (attachment.DataBase64 is null)
            {
                throw new HarnessAttachmentException(HarnessAttachmentException.InvalidData, attachment.Name);
            }

            if (IsImage(attachment))
            {
                continue;
            }

            var bytes = Decode(attachment.DataBase64);
            if (bytes is null || (!IsTextMime(attachment.Mime) && !TextExtensions.Contains(Path.GetExtension(attachment.Name)))
                || (!HasUtf16Bom(bytes) && LooksBinary(bytes)))
            {
                throw new HarnessAttachmentException(HarnessAttachmentException.Unsupported, attachment.Name, attachment.Mime);
            }
        }
    }

    /// <summary>UTF-16 узнаётся по BOM — тогда NUL в тексте не признак бинарности.</summary>
    private static bool HasUtf16Bom(byte[] bytes) =>
        bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF));

    /// <summary>Пишет элемент UserInput: картинка — image с data-URL, иначе — текстовый блок с содержимым файла.</summary>
    public static void Write(Utf8JsonWriter writer, Attachment attachment)
    {
        if (IsImage(attachment))
        {
            writer.WriteStartObject();
            writer.WriteString("type", "image");
            writer.WriteStartObject("image");
            writer.WriteString("url", $"data:{attachment.Mime.Trim()};base64,{attachment.DataBase64}");
            writer.WriteEndObject();
            writer.WriteEndObject();
            return;
        }

        var text = DecodeText(Decode(attachment.DataBase64!) ?? []);
        writer.WriteStartObject();
        writer.WriteString("type", "text");
        writer.WriteString("text", TextLimits.Truncate("Файл " + attachment.Name + ":\n" + text, MaxTextChars, out _));
        writer.WriteStartArray("text_elements");
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static bool IsTextMime(string mime) => mime.Trim().StartsWith("text/", StringComparison.OrdinalIgnoreCase);

    private static bool LooksBinary(byte[] bytes)
    {
        var limit = Math.Min(bytes.Length, SniffBytes);
        for (var i = 0; i < limit; i++)
        {
            if (bytes[i] == 0)
            {
                return true;
            }
        }

        return false;
    }

    private static byte[]? Decode(string base64)
    {
        try
        {
            return Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static string DecodeText(byte[] bytes) => bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF
        ? Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3)
        : bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE
            ? Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2)
            : Encoding.UTF8.GetString(bytes);
}
