using System.Text;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Remote;

/// <summary>
/// Декоратор stdout канала (раздел 15): всё, что <see cref="RpcWriter"/> пишет оболочке, уходит в настоящий поток
/// и ответвляется в <see cref="RemoteHub"/> — по строкам кадра. Так телефон видит те же уведомления, что оболочка,
/// без правок <see cref="RpcWriter"/>/<see cref="OutboundCalls"/>: hub сам отбирает нужные методы.
/// Никогда не бросает и не меняет порядок записи: ответвление — после записи в поток, под своим замком.
/// </summary>
public sealed class RemoteTap : TextWriter
{
    /// <summary>Хвост без перевода строки больше этого — не наш кадр, забываем (иначе копился бы вечно).</summary>
    private const int MaxPendingChars = 8 * 1024 * 1024;

    private readonly TextWriter _inner;
    private readonly RemoteHub _hub;
    private readonly object _gate = new();
    private readonly StringBuilder _pending = new();

    public RemoteTap(TextWriter inner, RemoteHub hub)
    {
        _inner = inner;
        _hub = hub;
    }

    public override Encoding Encoding => _inner.Encoding;

    public override void Write(char value)
    {
        _inner.Write(value);
        Stash([value]);
    }

    public override void Write(string? value)
    {
        _inner.Write(value);
        if (value is not null)
        {
            Stash(value);
        }
    }

    public override void Write(char[] buffer, int index, int count)
    {
        _inner.Write(buffer, index, count);
        Stash(buffer.AsSpan(index, count));
    }

    public override void WriteLine(string? value)
    {
        _inner.WriteLine(value);
        Stash(value + NewLine);
    }

    public override Task WriteAsync(string? value)
    {
        var written = _inner.WriteAsync(value);
        if (value is not null)
        {
            Stash(value);
        }

        return written;
    }

    public override Task WriteAsync(char[] buffer, int index, int count)
    {
        var written = _inner.WriteAsync(buffer, index, count);
        Stash(buffer.AsSpan(index, count));
        return written;
    }

    public override async Task WriteAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default)
    {
        await _inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        Stash(buffer.Span);
    }

    public override void Flush() => _inner.Flush();

    public override Task FlushAsync() => _inner.FlushAsync();

    public override Task FlushAsync(CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);

    /// <summary>Накопить текст и отдать в hub готовые строки (кадры заканчиваются <c>\n</c>).</summary>
    private void Stash(ReadOnlySpan<char> text)
    {
        if (_hub.Count == 0)
        {
            return;
        }

        string[] lines;
        lock (_gate)
        {
            _pending.Append(text);
            var complete = _pending.ToString();
            var lastNewline = complete.LastIndexOf('\n');
            if (lastNewline < 0)
            {
                if (_pending.Length > MaxPendingChars)
                {
                    _pending.Clear();
                }

                return;
            }

            lines = complete[..lastNewline].Split('\n');
            _pending.Remove(0, lastNewline + 1);
        }

        foreach (var line in lines)
        {
            if (line.Length > 0)
            {
                try
                {
                    _hub.Tap(line);
                }
                catch (Exception)
                {
                    // ответвление не должно ронять канал
                }
            }
        }
    }
}
