using System.Text;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Лог с памятью (R0.8c, <c>supervisor/logs/tail</c>): всё, что супервизор пишет в stderr, дублируется в кольцевой буфер
/// последних <c>N</c> строк в памяти. Читает буфер только <c>logs/tail</c> — в канал лог иначе не попадает.
/// Протокол в stderr не пишет (АДР-003), поэтому в буфере только диагностические строки. Строки копятся целыми:
/// <see cref="TextWriter.WriteLine(string?)"/> — граница; <c>Write</c> без перевода накапливается до неё.
/// </summary>
public sealed class RingTextWriter(TextWriter inner, int capacity) : TextWriter
{
    public const int DefaultCapacity = 2000;

    private readonly object _gate = new();
    private readonly Queue<string> _lines = new();
    private readonly StringBuilder _pending = new();

    public override Encoding Encoding => inner.Encoding;

    /// <summary>Последние <paramref name="lines"/> строк по порядку записи; меньше — сколько есть.</summary>
    public IReadOnlyList<string> Tail(int lines)
    {
        lock (_gate)
        {
            return _lines.Skip(Math.Max(0, _lines.Count - lines)).ToArray();
        }
    }

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _lines.Count;
            }
        }
    }

    public override void Write(char value)
    {
        inner.Write(value);
        lock (_gate)
        {
            _pending.Append(value);
        }
    }

    public override void Write(string? value)
    {
        inner.Write(value);
        lock (_gate)
        {
            _pending.Append(value);
        }
    }

    public override void Write(char[] buffer, int index, int count)
    {
        inner.Write(buffer, index, count);
        lock (_gate)
        {
            _pending.Append(buffer, index, count);
        }
    }

    public override void WriteLine(string? value)
    {
        inner.WriteLine(value);
        lock (_gate)
        {
            _pending.Append(value);
            CompleteLine();
        }
    }

    public override void WriteLine()
    {
        inner.WriteLine();
        lock (_gate)
        {
            CompleteLine();
        }
    }

    /// <summary>Незавершённая строка → буфер; лишнее за пределами ёмкости выбрасывается.</summary>
    private void CompleteLine()
    {
        _lines.Enqueue(_pending.ToString());
        _pending.Clear();
        while (_lines.Count > capacity)
        {
            _lines.Dequeue();
        }
    }
}
