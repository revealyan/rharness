using System.Text;
using Rharness.Protocol;

namespace Rharness.Supervisor.Files;

/// <summary>
/// Чтение текстового файла для <c>files/read</c>. Бинарность — NUL в первых 8 КБ (кроме BOM UTF-16: это текст); тогда
/// <c>{binary: true, mime, size}</c>. Кодировка по BOM (UTF-8 BOM, UTF-16 LE/BE), иначе строгая проверка UTF-8, иначе latin1
/// (байты один к одному — оболочка сумеет показать и сохранить). В канал текст всегда уходит UTF-8 без BOM. Лимит
/// <c>maxBytes</c> — по умолчанию 1 МБ (как <c>toolEnd.output</c>), не больше 8 МБ; сверх — <c>truncated: true</c>.
/// </summary>
public static class FileText
{
    public const int DefaultMaxBytes = 1024 * 1024;

    public const int HardMaxBytes = 8 * 1024 * 1024;

    /// <summary>Сколько байт смотрим в поисках NUL.</summary>
    public const int SniffBytes = 8 * 1024;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly UTF8Encoding LenientUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);

    public static int LimitOf(int? maxBytes) => Math.Clamp(maxBytes ?? DefaultMaxBytes, 1, HardMaxBytes);

    /// <param name="path">Относительный путь для ответа (с «/»).</param>
    public static async Task<FilesReadResult> ReadAsync(string fullPath, string path, int? maxBytes, CancellationToken ct)
    {
        await using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, useAsync: true);
        var size = stream.Length;
        var sniff = new byte[SniffBytes];
        var sniffed = await stream.ReadAtLeastAsync(sniff, sniff.Length, throwOnEndOfStream: false, ct).ConfigureAwait(false);
        var head = sniff.AsSpan(0, sniffed);
        if (!HasUtf16Bom(head) && head.IndexOf((byte)0) >= 0)
        {
            return new FilesReadResult(path, size, Binary: true, Mime: FileTypes.MimeOf(path));
        }

        var limit = Math.Min(size, LimitOf(maxBytes));
        var data = new byte[limit];
        stream.Position = 0;
        await stream.ReadExactlyAsync(data, ct).ConfigureAwait(false);
        return Decode(path, data, size, truncated: size > limit);
    }

    /// <summary>Содержимое целиком (для диффа некоммитнутого файла) с теми же правилами; null — бинарный.</summary>
    public static FilesReadResult Decode(string path, byte[] data, long size, bool truncated)
    {
        string text;
        FileEncoding encoding;
        if (data.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
        {
            (encoding, text) = (FileEncoding.Utf8Bom, Utf8(data[3..], truncated));
        }
        else if (data.AsSpan().StartsWith(new byte[] { 0xFF, 0xFE }))
        {
            (encoding, text) = (FileEncoding.Utf16, TrimLast(data[2..], truncated, Encoding.Unicode.GetString)); // FF FE — little endian
        }
        else if (data.AsSpan().StartsWith(new byte[] { 0xFE, 0xFF }))
        {
            (encoding, text) = (FileEncoding.Utf16, TrimLast(data[2..], truncated, Encoding.BigEndianUnicode.GetString)); // FE FF — big endian
        }
        else if (IsValidUtf8(data, truncated))
        {
            (encoding, text) = (FileEncoding.Utf8, Utf8(data, truncated));
        }
        else
        {
            (encoding, text) = (FileEncoding.Latin1, Encoding.Latin1.GetString(data));
        }

        return new FilesReadResult(path, size, Binary: false, text, encoding, truncated, FileTypes.LanguageOf(path));
    }

    /// <summary>Первые байты — UTF-16 LE или BE.</summary>
    public static bool HasUtf16Bom(ReadOnlySpan<byte> head) =>
        head.StartsWith(new byte[] { 0xFF, 0xFE }) || head.StartsWith(new byte[] { 0xFE, 0xFF });

    private static bool IsValidUtf8(byte[] data, bool truncated)
    {
        // в усечённом хвосте мог остаться кусок многобайного символа (до 3 байт) — пробуем без него
        for (var trim = 0; trim <= (truncated ? 3 : 0); trim++)
        {
            try
            {
                StrictUtf8.GetString(trim == 0 ? data : data[..^trim]);
                return true;
            }
            catch (DecoderFallbackException)
            {
                // пробуем отрезать ещё байт
            }
        }

        return false;
    }

    private static string Utf8(byte[] data, bool truncated)
    {
        var text = LenientUtf8.GetString(data);
        return truncated ? text.TrimEnd('�') : text; // оборванный многобайный символ стал U+FFFD — убираем
    }

    private static string TrimLast(byte[] data, bool truncated, Func<byte[], string> decode) =>
        decode(truncated && data.Length % 2 == 1 ? data[..^1] : data);
}
