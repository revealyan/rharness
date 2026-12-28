using System.Buffers.Binary;
using System.IO.Compression;

namespace Rharness.Desktop.Tests;

/// <summary>
/// PNG-фикстура без библиотек (как make-png.mjs в R0.4a): <paramref name="width"/>×<paramref name="height"/>, тёмный фон, красный
/// квадрат слева и синий круг справа — чтобы было что разглядывать на снимках и что спросить у харнеса в живой проверке.
/// </summary>
internal static class TestPng
{
    public static byte[] Render(int width = 64, int height = 40)
    {
        var raw = new byte[(width * 3 + 1) * height];
        for (var y = 0; y < height; y++)
        {
            raw[y * (width * 3 + 1)] = 0; // фильтр none
            for (var x = 0; x < width; x++)
            {
                var (r, g, b) = x < width / 3 && y > height / 4 && y < height * 3 / 4 ? (220, 30, 30)
                    : InsideCircle(x, y, width * 3 / 4, height / 2, height / 3) ? (30, 60, 220)
                    : (28, 32, 44);
                var i = y * (width * 3 + 1) + 1 + x * 3;
                raw[i] = (byte)r;
                raw[i + 1] = (byte)g;
                raw[i + 2] = (byte)b;
            }
        }

        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4, 4), height);
        ihdr[8] = 8; // бит на канал
        ihdr[9] = 2; // truecolor
        ihdr[10] = 0; // deflate
        ihdr[11] = 0; // adaptive
        ihdr[12] = 0; // без чересстрочности
        return [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Chunk("IHDR", ihdr), .. Chunk("IDAT", Deflate(raw)), .. Chunk("IEND", [])];
    }

    private static bool InsideCircle(int x, int y, int cx, int cy, int radius)
    {
        var dx = x - cx;
        var dy = y - cy;
        return dx * dx + dy * dy <= radius * radius;
    }

    private static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    private static byte[] Chunk(string type, byte[] data)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        var typed = new byte[4 + data.Length];
        System.Text.Encoding.ASCII.GetBytes(type).CopyTo(typed, 0);
        data.CopyTo(typed, 4);
        var crc = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(crc, (int)Crc32(typed));
        return [.. length, .. typed, .. crc];
    }

    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (var b in data)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
            }
        }

        return ~crc;
    }
}
