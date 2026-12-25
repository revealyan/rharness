using System.Text;

namespace Rharness.Client;

/// <summary>
/// Хвост stderr супервизора — последние <paramref name="capacity"/> символов (по умолчанию 4 КБ, как в разделе 4 протокола
/// для <c>stderrTail</c>). stderr — только лог, но при крахе процесса по нему видно причину, поэтому копим не всё, а хвост.
/// </summary>
public sealed class StderrTail(int capacity = 4096)
{
    private readonly StringBuilder _buffer = new(capacity);
    private readonly object _gate = new();

    /// <summary>Добавляет кусок текста; всё, что не влезло в лимит, отбрасывается с начала.</summary>
    public void Append(string chunk)
    {
        lock (_gate)
        {
            _buffer.Append(chunk);
            if (_buffer.Length > capacity)
            {
                _buffer.Remove(0, _buffer.Length - capacity);
            }
        }
    }

    /// <summary>Накопленный хвост; пустая строка — если stderr молчал.</summary>
    public override string ToString()
    {
        lock (_gate)
        {
            return _buffer.ToString();
        }
    }
}
