using System.Text;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>
/// «stdout» канала в тестах: строковый писатель, у которого запись и снимок (для чтения кадров) идут под одним
/// замком — насос событий пишет кадры параллельно с проверками теста, StringWriter без замка рвёт кадр при чтении.
/// </summary>
internal sealed class LockedStringWriter : TextWriter
{
    private readonly StringBuilder _buffer = new();

    public override Encoding Encoding => Encoding.UTF8;

    /// <summary>Только завершённые строки: неполный последний кадр ещё пишут.</summary>
    public string CompleteLines()
    {
        lock (_buffer)
        {
            var text = _buffer.ToString();
            var lastNewline = text.LastIndexOf('\n');
            return lastNewline < 0 ? string.Empty : text[..(lastNewline + 1)];
        }
    }

    public override void Write(char value)
    {
        lock (_buffer)
        {
            _buffer.Append(value);
        }
    }

    public override void Write(string? value)
    {
        lock (_buffer)
        {
            _buffer.Append(value);
        }
    }

    public override void Write(char[] buffer, int index, int count)
    {
        lock (_buffer)
        {
            _buffer.Append(buffer, index, count);
        }
    }

    public override Task WriteAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled(cancellationToken);
        }

        lock (_buffer)
        {
            _buffer.Append(buffer.Span);
        }

        return Task.CompletedTask;
    }

    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
