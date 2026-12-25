using Rharness.Protocol;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Единственный писатель канала: ответы хоста и исходящие запросы/уведомления супервизора идут только через него —
/// по одному кадру за раз, без перемешивания (docs/protocol.md, раздел 1). Кадр — <see cref="RpcFraming.Encode"/>.
/// Протокол — только stdout; stderr сюда не попадает.
/// </summary>
public sealed class RpcWriter
{
    private readonly TextWriter _output;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <param name="output">Поток stdout (или любой TextWriter в тестах); кодировка — забота потока, здесь только текст.</param>
    public RpcWriter(TextWriter output) => _output = output;

    /// <summary>Пишет сообщение одним кадром и сбрасывает буфер потока: завершение задачи = кадр уже в потоке.</summary>
    public async Task WriteAsync(RpcMessage message, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await _output.WriteAsync(RpcFraming.Encode(message)).ConfigureAwait(false);
            await _output.FlushAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }
}
