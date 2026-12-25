using System.Threading.Channels;
using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Фейк транспорта для тестов (фиктивный супервизор на строках): две очереди — «супервизору» уходит то, что клиент
/// пишет (<see cref="ReceiveAsync"/>), «клиенту» — то, что тест шлёт от имени супервизора (<see cref="Send"/>).
/// <see cref="Close"/> имитирует обрыв: чтение клиента заканчивается, запись бросает <see cref="IOException"/>,
/// <see cref="Closed"/> завершается с кодом выхода и хвостом stderr.
/// </summary>
public sealed class InMemoryTransport : IDuplexTransport
{
    private readonly Channel<string> _toSupervisor = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Channel<string> _toClient = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
    private readonly TaskCompletionSource<TransportClosed> _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _closedFlag;

    /// <inheritdoc />
    public Task<TransportClosed> Closed => _closed.Task;

    /// <summary>Канал оборван (<see cref="Close"/> или <see cref="DisposeAsync"/>).</summary>
    public bool IsClosed => Volatile.Read(ref _closedFlag) == 1;

    /// <inheritdoc />
    public Task WriteAsync(string frame, CancellationToken ct = default) =>
        _toSupervisor.Writer.TryWrite(frame)
            ? Task.CompletedTask
            : Task.FromException(new IOException("Канал закрыт."));

    /// <inheritdoc />
    public IAsyncEnumerable<string> ReadAsync(CancellationToken ct = default) => _toClient.Reader.ReadAllAsync(ct);

    /// <summary>Следующий кадр, который клиент написал супервизору (без конечного <c>\n</c>).</summary>
    public async Task<string> ReceiveAsync(CancellationToken ct = default)
    {
        var frame = await _toSupervisor.Reader.ReadAsync(ct).ConfigureAwait(false);
        return frame.TrimEnd('\r', '\n');
    }

    /// <summary>Кадр от имени супервизора клиенту; конечный <c>\n</c> добавляется, если его нет.</summary>
    public void Send(string frame) => _toClient.Writer.TryWrite(frame.EndsWith('\n') ? frame : frame + RpcFraming.LineFeed);

    /// <summary>Обрыв канала: клиент видит EOF, <see cref="Closed"/> завершается с кодом выхода и хвостом stderr.</summary>
    public void Close(int? exitCode = 0, string? stderrTail = null)
    {
        if (Interlocked.Exchange(ref _closedFlag, 1) != 0)
        {
            return;
        }

        _toClient.Writer.TryComplete();
        _toSupervisor.Writer.TryComplete();
        _closed.TrySetResult(new TransportClosed(exitCode, stderrTail));
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Close();
        return ValueTask.CompletedTask;
    }
}
