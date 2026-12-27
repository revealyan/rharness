using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Вложения из файлов и буфера обмена (features 1.17, R0.4): mime по расширению, чтение файла в base64, картинка из
/// буфера как <c>image.png</c>. Лимиты канала — <see cref="AttachmentLimits"/>; сверх — <see cref="TooLarge"/>, чтобы
/// не гнать 30 МБ по каналу ради отказа супервизора. Классификация «картинка / текст / бинарное» — на супервизоре
/// (адаптер знает, что примет харнес); здесь только то, что нужно для чипа и эскиза.
/// </summary>
public static class AttachmentFiles
{
    /// <summary>Файл больше лимита канала — текст для красной строки композера.</summary>
    public static string TooLarge(string name, long bytes) =>
        $"Файл «{name}» больше {Formatting.Bytes(AttachmentLimits.MaxFileBytes)} — не прикреплён.";

    /// <summary>Имя файла из пути (без каталога); вставка из буфера — <paramref name="fallbackName"/>.</summary>
    public static string NameOf(string? path, string fallbackName = "image.png") =>
        string.IsNullOrWhiteSpace(path) ? fallbackName : System.IO.Path.GetFileName(path);

    /// <summary>Mime по расширению; неизвестное — <c>application/octet-stream</c>.</summary>
    public static string GuessMime(string name)
    {
        var extension = System.IO.Path.GetExtension(name).ToLowerInvariant();
        return extension switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".bmp" => "image/bmp",
            ".svg" => "image/svg+xml",
            ".pdf" => "application/pdf",
            ".txt" or ".log" => "text/plain",
            ".md" => "text/markdown",
            ".csv" => "text/csv",
            ".json" => "application/json",
            ".xml" => "application/xml",
            ".yaml" or ".yml" => "application/yaml",
            ".html" or ".htm" => "text/html",
            ".css" => "text/css",
            ".js" or ".mjs" or ".cjs" => "application/javascript",
            ".ts" or ".tsx" => "application/typescript",
            ".zip" => "application/zip",
            _ => "application/octet-stream",
        };
    }

    /// <summary>Картинка, которую API принимает content-блоком (тот же список, что у адаптера Claude).</summary>
    public static bool IsImage(string? mime) => mime?.ToLowerInvariant() is "image/png" or "image/jpeg" or "image/jpg" or "image/gif" or "image/webp";

    /// <summary>Вложение из файла: читает байты (лимит — <see cref="AttachmentLimits.MaxFileBytes"/>, сверх — null и причина).</summary>
    public static async Task<(Attachment? Attachment, string? Error)> FromFileAsync(string path, CancellationToken ct = default)
    {
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            return (null, $"Файл «{System.IO.Path.GetFileName(path)}» не найден.");
        }

        if (info.Length > AttachmentLimits.MaxFileBytes)
        {
            return (null, TooLarge(info.Name, info.Length));
        }

        var bytes = await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
        var name = info.Name;
        return (new Attachment(name, GuessMime(name), bytes.Length, Convert.ToBase64String(bytes), path), null);
    }

    /// <summary>Картинка из буфера обмена (уже PNG-байты) под именем <c>image.png</c>; счётчик — если в одном сообщении несколько.</summary>
    public static (Attachment? Attachment, string? Error) FromPng(byte[] png, int index = 0)
    {
        if (png.Length > AttachmentLimits.MaxFileBytes)
        {
            return (null, TooLarge("image.png", png.Length));
        }

        var name = index <= 0 ? "image.png" : $"image-{index + 1}.png";
        return (new Attachment(name, "image/png", png.Length, Convert.ToBase64String(png)), null);
    }

    /// <summary>Байты вложения (декодирование base64) — для эскиза; битая строка — null.</summary>
    public static byte[]? Decode(string? base64)
    {
        if (string.IsNullOrEmpty(base64))
        {
            return null;
        }

        try
        {
            return Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
