using System.Text;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude;

/// <summary>Что харнес умеет принять во вложении: картинка (content-блок image) · текст (текстовый блок) · бинарное (не примет).</summary>
internal enum AttachmentKind { Image, Text, Binary }

/// <summary>
/// Классификация вложений для Claude Code (R0.4): картинки png/jpeg/gif/webp API принимает content-блоком <c>image</c>
/// (проверено живьём на 2.1.229), остальное — текстом; бинарное не-картинка харнесу не передать → -32602.
/// Правило то же, что у <c>files/read</c>: NUL в первых 8 КБ — бинарное; mime — подсказка, расширение — вторая,
/// содержимое — последняя инстанция. UTF-16 узнаётся по BOM, остальное читается как UTF-8.
/// </summary>
internal static class ClaudeAttachments
{
    /// <summary>Текстовый блок режется до 1 МБ символов — как вывод инструмента (<see cref="TextLimits.MaxToolOutputChars"/>).</summary>
    public const int MaxTextChars = TextLimits.MaxToolOutputChars;

    private const int SniffBytes = 8192;

    private static readonly HashSet<string> ImageMimes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/png", "image/jpeg", "image/jpg", "image/gif", "image/webp",
    };

    /// <summary>«Текстовые» application/*: json, xml, код, yaml; svg — тоже текст.</summary>
    private static readonly HashSet<string> TextMimes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/json", "application/ld+json", "application/x-ndjson", "application/xml", "application/xhtml+xml", "application/svg+xml",
        "application/javascript", "application/typescript", "application/x-yaml", "application/yaml", "application/toml",
        "application/x-sh", "application/sql", "application/graphql", "application/proto",
    };

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".markdown", ".rst", ".text", ".log", ".csv", ".tsv", ".json", ".xml", ".yaml", ".yml", ".toml", ".ini", ".cfg", ".conf",
        ".env", ".cs", ".csproj", ".fs", ".fsproj", ".vb", ".js", ".jsx", ".mjs", ".cjs", ".ts", ".tsx", ".py", ".rb", ".php", ".java", ".kt",
        ".kts", ".go", ".rs", ".c", ".h", ".cpp", ".hpp", ".cc", ".hh", ".swift", ".scala", ".sh", ".bash", ".zsh", ".ps1", ".psm1", ".bat",
        ".cmd", ".sql", ".html", ".htm", ".css", ".scss", ".less", ".svg", ".razor", ".axaml", ".xaml", ".props", ".targets", ".sln", ".slnx",
        ".editorconfig", ".lua", ".pl", ".r", ".dart", ".ex", ".exs", ".erl", ".clj", ".jl", ".vim", ".cmake", ".gradle", ".properties",
        ".proto", ".tf", ".lock", ".gitignore", ".dockerfile", ".makefile", ".mk",
    };

    public static AttachmentKind Classify(Attachment attachment)
    {
        var mime = attachment.Mime.Trim();
        var kind = ImageMimes.Contains(mime) ? AttachmentKind.Image
            : mime.Equals("image/svg+xml", StringComparison.OrdinalIgnoreCase) ? AttachmentKind.Text
            : mime.StartsWith("image/", StringComparison.OrdinalIgnoreCase) ? AttachmentKind.Binary // bmp, tiff, heic — API не принимает
            : mime.StartsWith("text/", StringComparison.OrdinalIgnoreCase) || TextMimes.Contains(mime) ? AttachmentKind.Text
            : TextExtensions.Contains(Path.GetExtension(attachment.Name)) ? AttachmentKind.Text
            : AttachmentKind.Binary;
        if (kind == AttachmentKind.Binary)
        {
            return kind;
        }

        // картинка mime обещает, но содержимое может оказаться не картинкой (NUL в PNG тоже бывает — для image не нюхаем)
        return kind == AttachmentKind.Text && LooksBinary(Sniff(attachment)) ? AttachmentKind.Binary : kind;
    }

    /// <summary>Байты вложения; недекодируемый base64 — <see cref="HarnessAttachmentException"/> (<c>invalidData</c>).</summary>
    public static byte[] Decode(Attachment attachment)
    {
        try
        {
            return Convert.FromBase64String(attachment.DataBase64 ?? string.Empty);
        }
        catch (FormatException e)
        {
            throw new HarnessAttachmentException(HarnessAttachmentException.InvalidData, attachment.Name, e.Message);
        }
    }

    /// <summary>Текст файла: UTF-16 по BOM, иначе UTF-8 (битые последовательности — U+FFFD); BOM убирается.</summary>
    public static string DecodeText(byte[] bytes)
    {
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2).TrimStart(Bom);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return new UnicodeEncoding(bigEndian: true, byteOrderMark: false).GetString(bytes, 2, bytes.Length - 2).TrimStart(Bom);
        }

        var text = new UTF8Encoding(false, false).GetString(bytes);
        return text.Length > 0 && text[0] == Bom ? text[1..] : text;
    }

    private const char Bom = (char)0xFEFF; // U+FEFF: в исходнике символ невидим, поэтому кодом

    /// <summary>Текстовый блок «Файл <name>:» с содержимым; длиннее 1 МБ — обрезается с пометкой (целиком харнес прочтёт инструментом по пути).</summary>
    public static string TextBlock(Attachment attachment)
    {
        var header = "Файл " + attachment.Name + (string.IsNullOrEmpty(attachment.Path) ? "" : " (" + attachment.Path + ")") + ":\n";
        var text = TextLimits.Truncate(DecodeText(Decode(attachment)), MaxTextChars, out var truncated);
        if (!truncated)
        {
            return header + text;
        }

        var note = "\n\n…(файл обрезан до 1 МБ" + (string.IsNullOrEmpty(attachment.Path) ? "" : "; целиком — " + attachment.Path) + ")";
        return header + text + note;
    }

    /// <summary>Первые 8 КБ бинарных (10 924 символа base64 — кратно 4, режем по границе четвёрки) — понюхать на NUL.</summary>
    private static byte[] Sniff(Attachment attachment)
    {
        var base64 = attachment.DataBase64 ?? string.Empty;
        var head = base64.Length > SniffBase64Chars ? base64[..SniffBase64Chars] : base64;
        return Decode(attachment with { DataBase64 = head });
    }

    private const int SniffBase64Chars = SniffBytes / 3 * 4;

    private static bool LooksBinary(byte[] bytes) => Array.IndexOf(bytes, (byte)0) >= 0;
}
