using System.Text;

namespace Rharness.Supervisor.Storage;

/// <summary>Прочитанный файл родного хранилища: записи в порядке файла и счётчики лимитов импорта.</summary>
/// <param name="LineCount">Всего строк в файле (для файлов > 50 МБ — только прочитанный хвост).</param>
public sealed record NativeFile(
    IReadOnlyList<NativeRecord> Records,
    long LineCount,
    int SkippedLines,
    bool Truncated)
{
    public long SizeBytes { get; init; }
}

/// <summary>
/// Чтение файлов <c>&lt;id&gt;.jsonl</c> построчно, только чтение (файл может дописываться живым Claude Code —
/// <c>FileShare.ReadWrite</c>). Список читает голову и хвост файла (у владельца файлы до 160 МБ — полный разбор
/// только при импорте); импорт — весь файл с лимитами: больше 50 МБ или 20 000 строк → только последние 2 000 записей
/// (<c>truncated</c>). Битые строки (не JSON, без <c>type</c>) пропускаются и считаются.
/// </summary>
public static class ClaudeNativeReader
{
    public const long MaxImportBytes = 50L * 1024 * 1024;

    public const int MaxImportLines = 20_000;

    public const int TailLines = 2_000;

    /// <summary>Строк головы и хвоста для списка.</summary>
    public const int SampleLines = 200;

    private const int ChunkBytes = 64 * 1024;

    /// <summary>Голова файла (до <see cref="SampleLines"/> записей). <c>Complete</c> — файл кончился раньше: хвост не нужен.</summary>
    public static (IReadOnlyList<NativeRecord> Head, bool Complete) ReadHead(string path)
    {
        List<NativeRecord> records = [];
        using var stream = Open(path);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (records.Count < SampleLines && reader.ReadLine() is { } line)
        {
            if (ClaudeNativeRecord.Parse(line) is { } record)
            {
                records.Add(record);
            }
        }

        return (records, reader.EndOfStream);
    }

    /// <summary>Последние <paramref name="maxLines"/> строк файла, чтение с конца блоками; обрезанная строка на границе отбрасывается.</summary>
    public static List<string> Tail(string path, int maxLines)
    {
        using var stream = Open(path);
        var position = stream.Length;
        var newlines = 0;
        List<byte[]> chunks = [];
        while (position > 0 && newlines <= maxLines)
        {
            var size = (int)Math.Min(ChunkBytes, position);
            position -= size;
            var buffer = new byte[size];
            stream.Seek(position, SeekOrigin.Begin);
            stream.ReadExactly(buffer);
            newlines += Count(buffer, (byte)'\n');
            chunks.Add(buffer);
        }

        chunks.Reverse();
        var lines = Encoding.UTF8.GetString(chunks.SelectMany(c => c).ToArray())
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToList();
        if (position > 0 && lines.Count > 0)
        {
            lines.RemoveAt(0); // чтение с конца разрезало первую строку блока
        }

        return lines.Count > maxLines ? lines[^maxLines..] : lines;
    }

    /// <summary>Весь файл с лимитами импорта: &gt; 50 МБ — только хвост; ≤ 50 МБ, но &gt; 20 000 строк — последние 2 000 записей.</summary>
    public static NativeFile Read(string path)
    {
        var size = new FileInfo(path).Length;
        if (size > MaxImportBytes)
        {
            return Parse(Tail(path, TailLines), size, truncated: true);
        }

        List<string> lines = [];
        using var stream = Open(path);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            lines.Add(line);
        }

        var truncated = lines.Count > MaxImportLines;
        return Parse(truncated ? lines[^TailLines..] : lines, size, truncated, lines.Count);
    }

    private static NativeFile Parse(List<string> lines, long size, bool truncated, long? totalLines = null)
    {
        List<NativeRecord> records = [];
        var skipped = 0;
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (ClaudeNativeRecord.Parse(line) is { } record)
            {
                records.Add(record);
            }
            else
            {
                skipped++;
            }
        }

        return new NativeFile(records, totalLines ?? lines.Count, skipped, truncated) { SizeBytes = size };
    }

    private static FileStream Open(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private static int Count(byte[] buffer, byte value)
    {
        var count = 0;
        foreach (var b in buffer)
        {
            if (b == value)
            {
                count++;
            }
        }

        return count;
    }
}
