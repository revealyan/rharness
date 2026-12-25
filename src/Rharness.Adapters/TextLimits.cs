namespace Rharness.Adapters;

/// <summary>
/// Лимиты текста в канале (docs/protocol.md, раздел 4): вывод инструмента режется до 1 МБ с <c>truncated: true</c>
/// (полный результат — не в канале), хвост stderr — последние 4 КБ.
/// </summary>
public static class TextLimits
{
    public const int MaxToolOutputChars = 1_048_576;
    public const int StderrTailChars = 4_096;

    /// <summary>Режет строку до лимита; <paramref name="truncated"/> = true, если резали.</summary>
    public static string Truncate(string text, int maxChars, out bool truncated)
    {
        if (text.Length <= maxChars)
        {
            truncated = false;
            return text;
        }

        truncated = true;
        return text[..maxChars];
    }

    /// <summary>Последние <paramref name="maxChars"/> символов (или вся строка, если короче).</summary>
    public static string Tail(string text, int maxChars) => text.Length <= maxChars ? text : text[^maxChars..];

    /// <summary>Дописывает кусок к хвосту, не удерживая больше <paramref name="maxChars"/> символов.</summary>
    public static string AppendToTail(string tail, string chunk, int maxChars) => Tail(tail + chunk, maxChars);
}
