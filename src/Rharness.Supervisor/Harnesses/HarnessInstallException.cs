namespace Rharness.Supervisor.Harnesses;

/// <summary>
/// Установка харнеса не удалась. <see cref="Exception.Message"/> — текст для человека: причина и, если был
/// вывод процесса, его хвост (последние <see cref="TailLength"/> символов). Хост отдаёт его в HARNESS_INSTALL_FAILED.
/// </summary>
public sealed class HarnessInstallException : Exception
{
    /// <summary>Сколько символов вывода оставляем в сообщении.</summary>
    public const int TailLength = 2048;

    public string Harness { get; }

    /// <summary>Хвост вывода процесса или текст сетевой ошибки; null, если вывода не было.</summary>
    public string? OutputTail { get; }

    public HarnessInstallException(string harness, string reason, string? outputTail = null, Exception? innerException = null)
        : base(Format(reason, outputTail), innerException)
    {
        Harness = harness;
        OutputTail = outputTail;
    }

    /// <summary>Последние <see cref="TailLength"/> символов текста без пустых краёв; пусто → null.</summary>
    public static string? Tail(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        return trimmed.Length <= TailLength ? trimmed : trimmed[^TailLength..];
    }

    private static string Format(string reason, string? tail) =>
        tail is null ? reason : reason + "\n\nПоследние строки вывода:\n" + tail;
}
