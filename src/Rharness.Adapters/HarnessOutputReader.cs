using System.Text;
using System.Text.Json;

namespace Rharness.Adapters;

/// <summary>
/// Читает stdout харнеса по строкам (одна строка = одно JSON-сообщение), парсит <see cref="JsonDocument"/>
/// и отдаёт адаптеру сырые сообщения; stderr параллельно копится в хвост (последние 4 КБ). Битая строка
/// не роняет поток — она приходит как сообщение с <see cref="HarnessMessage.Error"/>.
/// </summary>
public sealed class HarnessOutputReader
{
    private readonly TextReader _stdout;
    private readonly CancellationToken _ct;
    private readonly Task _stderrPump;
    private readonly object _tailLock = new();
    private string _stderrTail = string.Empty;

    /// <param name="ct">Токен чтения stdout: отмена останавливает <see cref="ReadAsync"/> (итератор без параметра —
    /// так анализатор xunit v3 в тестах не требует передавать токен при каждом вызове).</param>
    public HarnessOutputReader(TextReader stdout, TextReader stderr, CancellationToken ct = default)
    {
        _stdout = stdout;
        _ct = ct;
        _stderrPump = Task.Run(() => PumpStderrAsync(stderr));
    }

    public HarnessOutputReader(IHarnessProcess process, CancellationToken ct)
        : this(process.Stdout, process.Stderr, ct)
    {
    }

    /// <summary>Помпа stderr: завершается по EOF (процесс закрыл поток). Дождаться перед чтением <see cref="StderrTail"/> после смерти процесса.</summary>
    public Task StderrEof => _stderrPump;

    /// <summary>Последние 4 КБ stderr на текущий момент — для <c>processState</c> и <see cref="HarnessStartException"/>.</summary>
    public string StderrTail
    {
        get
        {
            lock (_tailLock)
            {
                return _stderrTail;
            }
        }
    }

    /// <summary>Строкы stdout до EOF; пустые строки пропускаются. Сообщения освобождает потребитель.</summary>
    public async IAsyncEnumerable<HarnessMessage> ReadAsync()
    {
        while (true)
        {
            var line = await _stdout.ReadLineAsync(_ct);
            if (line is null)
            {
                yield break;
            }

            if (!string.IsNullOrWhiteSpace(line))
            {
                yield return Parse(line);
            }
        }
    }

    private static HarnessMessage Parse(string line)
    {
        try
        {
            var document = JsonDocument.Parse(line);
            var kind = document.RootElement.ValueKind;
            if (kind != JsonValueKind.Object)
            {
                document.Dispose();
                return HarnessMessage.Malformed(line, "корень не объект: " + kind);
            }

            return HarnessMessage.Parsed(line, document);
        }
        catch (JsonException ex)
        {
            return HarnessMessage.Malformed(line, ex.Message);
        }
    }

    private async Task PumpStderrAsync(TextReader stderr)
    {
        var buffer = new char[2048];
        int read;
        while ((read = await stderr.ReadAsync(buffer.AsMemory())) > 0)
        {
            var chunk = new string(buffer, 0, read);
            lock (_tailLock)
            {
                _stderrTail = TextLimits.AppendToTail(_stderrTail, chunk, TextLimits.StderrTailChars);
            }
        }
    }
}
