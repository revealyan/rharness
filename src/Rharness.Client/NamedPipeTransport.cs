using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.CompilerServices;
using System.Text;
using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Транспорт «оболочка ↔ standalone-супервизор» (R0.5b, АДР-002): <b>пара</b> именованных пайпов адреса <c>pipeName</c> —
/// <c>.in</c> (оболочка → супервизор, <see cref="PipeDirection.Out"/>) и <c>.out</c> (супервизор → оболочка,
/// <see cref="PipeDirection.In"/>); открываются в этом порядке — так супервизор принимает пару. На каждом дескрипторе одна
/// операция: читаем <c>.out</c>, пишем <c>.in</c>. Кадр — одна JSON-строка UTF-8 с <c>\n</c> (АДР-003). Разрыв (супервизор
/// вышел, труба оборвана) — <see cref="Closed"/> с <c>ExitCode = null</c>: код выхода чужого процесса отсюда не виден.
/// <see cref="DisposeAsync"/> — только отключиться: супервизор и его сессии живут дальше. Пишет кадры по одному через
/// семафор — без перемешивания.
/// </summary>
public sealed class NamedPipeTransport : IDuplexTransport
{
    /// <summary>Сколько ждать пару пайпов: супервизор уже поднят — сразу; поднимается — повторяем до таймаута.</summary>
    public static readonly TimeSpan DefaultConnectTimeout = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(100);
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly NamedPipeClientStream _inbound;
    private readonly NamedPipeClientStream _outbound;
    private readonly StreamReader _reader;
    private readonly StreamWriter _writer;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly TaskCompletionSource<TransportClosed> _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _disposed;

    private NamedPipeTransport(NamedPipeClientStream inbound, NamedPipeClientStream outbound)
    {
        _inbound = inbound;
        _outbound = outbound;
        _reader = new StreamReader(outbound, Utf8, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);
        _writer = new StreamWriter(inbound, Utf8, bufferSize: 4096, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
    }

    /// <inheritdoc />
    public Task<TransportClosed> Closed => _closed.Task;

    /// <summary>
    /// Подключается к паре пайпов <paramref name="pipeName"/> (базовое имя). Пайпов нет (супервизор ещё поднимается) —
    /// повторяем каждые 100 мс до <paramref name="timeout"/>; заняты другим клиентом — ждём и тоже заканчиваем таймаутом.
    /// </summary>
    /// <exception cref="TimeoutException">Не подключились за таймаут.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> отменён.</exception>
    public static async Task<NamedPipeTransport> ConnectAsync(string pipeName, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var budget = timeout ?? DefaultConnectTimeout;
        var watch = Stopwatch.StartNew();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var left = budget - watch.Elapsed;
            if (left <= TimeSpan.Zero)
            {
                throw new TimeoutException($"Супервизор не слушает пайпы {pipeName}{SupervisorPipeName.InboundSuffix}/{SupervisorPipeName.OutboundSuffix} за {budget.TotalSeconds:0.#} с");
            }

            try
            {
                // подключение блокирующее — не на UI-потоке; ct не передаём в Task.Run: открывшуюся пару при отмене закрываем сами
                var transport = await Task.Run(() => Open(pipeName, left), CancellationToken.None).ConfigureAwait(false);
                if (ct.IsCancellationRequested)
                {
                    await transport.DisposeAsync().ConfigureAwait(false);
                    ct.ThrowIfCancellationRequested();
                }

                return transport;
            }
            catch (Exception e) when (e is IOException or TimeoutException)
            {
                await Task.Delay(RetryDelay, ct).ConfigureAwait(false); // нет пайпа или занят — супервизор, возможно, ещё стартует
            }
        }
    }

    private static NamedPipeTransport Open(string pipeName, TimeSpan left)
    {
        var ms = (int)Math.Clamp(left.TotalMilliseconds, 1, int.MaxValue);
        var inbound = new NamedPipeClientStream(".", SupervisorPipeName.Inbound(pipeName), PipeDirection.Out, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            inbound.Connect(ms);
            var outbound = new NamedPipeClientStream(".", SupervisorPipeName.Outbound(pipeName), PipeDirection.In, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                outbound.Connect(ms);
                return new NamedPipeTransport(inbound, outbound);
            }
            catch
            {
                outbound.Dispose();
                throw;
            }
        }
        catch
        {
            inbound.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public async Task WriteAsync(string frame, CancellationToken ct = default)
    {
        await _writeGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await _writer.WriteAsync(frame).ConfigureAwait(false);
            await _writer.FlushAsync().ConfigureAwait(false);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<string> ReadAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        while (true)
        {
            string? line;
            try
            {
                line = await _reader.ReadLineAsync(ct).ConfigureAwait(false);
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException)
            {
                Close(e); // супервизор закрыл .out или вышел
                yield break;
            }

            if (line is null)
            {
                Close(null); // EOF
                yield break;
            }

            yield return line;
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            await _writer.DisposeAsync().ConfigureAwait(false); // сначала .in: супервизор видит EOF и закрывает соединение сам
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            // труба уже оборвана
        }

        _inbound.Dispose();
        _reader.Dispose();
        _outbound.Dispose();
        Close(null);
        _writeGate.Dispose();
    }

    private void Close(Exception? error) => _closed.TrySetResult(new TransportClosed(null, null, error));
}
