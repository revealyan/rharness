namespace Rharness.Protocol;

/// <summary>
/// Вложение к реплике человека (features 1.17, R0.4): по каналу идёт base64 (<see cref="DataBase64"/>), лимиты —
/// <see cref="AttachmentLimits"/>. Картинки (png/jpeg/gif/webp) адаптер Claude отправляет харнесу content-блоком <c>image</c>,
/// текстовые файлы — текстовым блоком «Файл <name>:» с содержимым; прочие бинарные → -32602 <c>unsupportedAttachment</c>.
/// В транскрипте (<see cref="UserMessageEvent"/>) остаются только сведения — <see cref="AttachmentInfo"/>, данные не хранятся.
/// </summary>
/// <param name="Name">Имя файла — для чипа в оболочке и заголовка текстового блока; без пути.</param>
/// <param name="Mime">Тип содержимого, <c>image/png</c>, <c>text/plain</c>… — по нему адаптер выбирает блок.</param>
/// <param name="SizeBytes">Размер данных в байтах (декодированных); оболочка показывает, супервизор не проверяет.</param>
/// <param name="DataBase64">Содержимое файла base64; без него вложение не принимается (-32602 <c>missingData</c>).</param>
/// <param name="Path">Откуда файл (путь на машине клиента, для чипа и чтобы харнес мог перечитать его сам); null — вставка из буфера.</param>
public sealed record Attachment(string Name, string Mime, long SizeBytes, string? DataBase64 = null, string? Path = null);

/// <summary>Сведения о вложении без данных — в <see cref="UserMessageEvent"/> (база и канал) и в <see cref="UserMessageReturnedNotification"/>.</summary>
public sealed record AttachmentInfo(string Name, string Mime, long SizeBytes, string? Path = null)
{
    public static AttachmentInfo From(Attachment attachment) => new(attachment.Name, attachment.Mime, attachment.SizeBytes, attachment.Path);

    /// <summary>Список без данных; null или пусто → null (поле <c>attachments</c> не пишется).</summary>
    public static AttachmentInfo[]? FromAll(IReadOnlyList<Attachment>? attachments) =>
        attachments is { Count: > 0 } list ? [.. list.Select(From)] : null;
}

/// <summary>
/// Лимиты вложений по каналу (docs/protocol.md, раздел 3): 10 МБ на файл, 25 МБ суммарно — сверх → -32602
/// <c>{field: "attachments", reason: "tooLarge"}</c>. Константы — здесь, чтобы оболочка могла отказать до отправки.
/// </summary>
public static class AttachmentLimits
{
    public const long MaxFileBytes = 10L * 1024 * 1024;

    public const long MaxTotalBytes = 25L * 1024 * 1024;

    /// <summary>Значения <c>reason</c> ошибки -32602 с <c>field: "attachments"</c>; <c>unsupportedAttachment</c> добавляет адаптер.</summary>
    public const string MissingData = "missingData";

    public const string Invalid = "invalid";

    public const string TooLarge = "tooLarge";

    /// <summary>Размер декодированных данных; null — строка не base64 (длина не кратна 4, посторонний символ или пробел, «=» не в конце).</summary>
    public static long? DecodedSize(string? base64)
    {
        if (base64 is null || base64.Length % 4 != 0 || base64.Length == 0)
        {
            return null;
        }

        var padding = 0;
        for (var i = base64.Length - 1; i >= 0 && base64[i] == '='; i--)
        {
            padding++;
        }

        if (padding > 2)
        {
            return null;
        }

        var end = base64.Length - padding;
        foreach (var c in base64.AsSpan(0, end))
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '+' || c == '/'))
            {
                return null;
            }
        }

        return base64.Length / 4 * 3 - padding;
    }

    /// <summary>Проверка списка: null — в порядке; иначе <c>reason</c> для -32602. Размер считается по данным, не по <see cref="Attachment.SizeBytes"/>.</summary>
    public static string? Check(IReadOnlyList<Attachment>? attachments, out long totalBytes)
    {
        totalBytes = 0;
        if (attachments is null)
        {
            return null;
        }

        foreach (var attachment in attachments)
        {
            if (string.IsNullOrEmpty(attachment.Name) || string.IsNullOrEmpty(attachment.Mime))
            {
                return Invalid;
            }

            if (string.IsNullOrEmpty(attachment.DataBase64))
            {
                return MissingData;
            }

            if (DecodedSize(attachment.DataBase64) is not { } size)
            {
                return Invalid;
            }

            if (size > MaxFileBytes)
            {
                return TooLarge;
            }

            totalBytes += size;
            if (totalBytes > MaxTotalBytes)
            {
                return TooLarge;
            }
        }

        return null;
    }
}
