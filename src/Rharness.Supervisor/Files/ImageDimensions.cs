namespace Rharness.Supervisor.Files;

/// <summary>
/// Размеры картинки из заголовка файла — PNG, JPEG, GIF, BMP, WebP, ICO — без декодирования и без новых пакетов:
/// оболочке хватает, чтобы разметить просмотр до расшифровки base64. Не распозналось — null.
/// </summary>
public static class ImageDimensions
{
    public static (int Width, int Height)? Read(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 24 && data.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47 })) // PNG: IHDR
        {
            return ((int)Be32(data[16..]), (int)Be32(data[20..]));
        }

        if (data.Length >= 10 && (data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8)))
        {
            return (Le16(data[6..]), Le16(data[8..]));
        }

        if (data.Length >= 26 && data.StartsWith("BM"u8)) // BMP: ширина/высота со знаком (минус — строки сверху вниз)
        {
            return (Math.Abs((int)Le32(data[18..])), Math.Abs((int)Le32(data[22..])));
        }

        if (data.Length >= 27 && data.StartsWith("RIFF"u8) && data[8..].StartsWith("WEBP"u8)) // минимум — заголовок VP8X
        {
            return WebP(data);
        }

        if (data.Length >= 16 && data[0] == 0xFF && data[1] == 0xD8) // JPEG: ищем SOF-маркер
        {
            return Jpeg(data);
        }

        if (data.Length >= 8 && data[0] == 0 && data[1] == 0 && data[2] == 1 && data[3] == 0) // ICO: первая запись каталога
        {
            return (data[6] == 0 ? 256 : data[6], data[7] == 0 ? 256 : data[7]);
        }

        return null;
    }

    private static (int Width, int Height)? Jpeg(ReadOnlySpan<byte> data)
    {
        var offset = 2;
        while (offset + 4 <= data.Length)
        {
            if (data[offset] != 0xFF)
            {
                return null; // испорченный поток
            }

            var marker = data[offset + 1];
            if (marker is 0xD8 or 0x01 or >= 0xD0 and <= 0xD7)
            {
                offset += 2; // без длины
                continue;
            }

            var length = (int)Be16(data[(offset + 2)..]);
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC)) // SOF0…SOF15 кроме DHT, JPG, DAC
            {
                return (Be16(data[(offset + 7)..]), Be16(data[(offset + 5)..]));
            }

            offset += 2 + length;
        }

        return null;
    }

    private static (int Width, int Height)? WebP(ReadOnlySpan<byte> data)
    {
        var chunk = data[12..]; // первый кусок после RIFF…WEBP
        if (chunk.StartsWith("VP8 "u8) && chunk.Length >= 18) // lossy: тег кадра (3), синхромаркер (3), ширина и высота по 14 бит
        {
            var bits = Le32(chunk[14..]);
            return ((int)(bits & 0x3FFF), (int)((bits >> 14) & 0x3FFF));
        }

        if (chunk.StartsWith("VP8L"u8) && chunk.Length >= 13) // lossless: сигнатура (1), затем 14 бит ширины-1 и 14 бит высоты-1
        {
            var bits = Le32(chunk[9..]);
            return ((int)((bits & 0x3FFF) + 1), (int)(((bits >> 14) & 0x3FFF) + 1));
        }

        if (chunk.StartsWith("VP8X"u8) && chunk.Length >= 15) // extended: флаги (1), холст минус один — по 24 бита
        {
            return (1 + Le24(chunk[9..]), 1 + Le24(chunk[12..]));
        }

        return null;
    }

    private static ushort Be16(ReadOnlySpan<byte> b) => (ushort)((b[0] << 8) | b[1]);

    private static uint Be32(ReadOnlySpan<byte> b) => ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];

    private static int Le16(ReadOnlySpan<byte> b) => b[0] | (b[1] << 8);

    private static int Le24(ReadOnlySpan<byte> b) => b[0] | (b[1] << 8) | (b[2] << 16);

    private static uint Le32(ReadOnlySpan<byte> b) => b[0] | ((uint)b[1] << 8) | ((uint)b[2] << 16) | ((uint)b[3] << 24);
}
