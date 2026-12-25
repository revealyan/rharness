using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Цикл чтения <see cref="RpcConnection"/>: строки транспорта → сообщения → диспетчер (<see cref="RpcConnection.Incoming"/>).
/// Всё диспетчеризуется в потоке цикла — порядок уведомлений (и seq событий одной сессии) сохраняется, обработчики
/// не должны блокировать надолго. Исключение обработчика не рвёт канал — уходит в <see cref="HandlerFailed"/>.
/// Конец потока (EOF, крах супервизора, Dispose) — ожидающие запросы получают <see cref="ChannelClosedException"/>.
/// </summary>
public sealed partial class RpcConnection
{
    /// <summary>Исключение в обработчике события или сбой I/O канала — канал продолжает работу.</summary>
    public event Action<Exception>? HandlerFailed;

    /// <summary>Строка канала, которая не разбирается как сообщение (не JSON, не объект) — в лог.</summary>
    public event Action<string>? InvalidFrame;

    private int _started;

    /// <summary>Запускает цикл чтения (один раз; повторный вызов — ничего). До этого ответы не читаются.</summary>
    public void Start()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) == 1, this);
        if (Interlocked.CompareExchange(ref _started, 1, 0) != 0)
        {
            return;
        }

        _loop = ReadLoopAsync(_stop.Token);
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var line in Transport.ReadAsync(ct).ConfigureAwait(false))
            {
                await DispatchAsync(line, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Dispose — ожидающие разберёт FailPending
        }
        catch (Exception e)
        {
            Raise(HandlerFailed, e);
        }
        finally
        {
            FailPending();
        }
    }

    private async Task DispatchAsync(string line, CancellationToken ct)
    {
        RpcMessage? message;
        try
        {
            message = RpcFraming.Decode(line);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            Raise(InvalidFrame, line);
            return;
        }

        try
        {
            if (message is null)
            {
                return;
            }

            if (message.Method is null)
            {
                OnResponse(message);
            }
            else if (message.Id is { } id)
            {
                await OnRequestAsync(id, message, ct).ConfigureAwait(false);
            }
            else
            {
                OnNotification(message);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Raise(HandlerFailed, e);
        }
    }

    private void OnResponse(RpcMessage response)
    {
        TaskCompletionSource<JsonElement?>? waiter = null;
        lock (_pending)
        {
            if (response.Id is { } id)
            {
                _pending.Remove(id, out waiter);
            }
        }

        if (waiter is null)
        {
            return; // чужой id или поздний ответ (таймаут уже вышел)
        }

        if (response.Error is { } error)
        {
            waiter.TrySetException(RpcException.From(error));
        }
        else
        {
            waiter.TrySetResult(response.Result);
        }
    }

    private void FailPending()
    {
        List<TaskCompletionSource<JsonElement?>> waiting;
        lock (_pending)
        {
            waiting = [.. _pending.Values];
            _pending.Clear();
        }

        if (waiting.Count == 0)
        {
            return;
        }

        var closed = Closed.IsCompletedSuccessfully ? Closed.Result : new TransportClosed();
        foreach (var waiter in waiting)
        {
            waiter.TrySetException(new ChannelClosedException(closed));
        }
    }

    private void Raise<T>(Action<T>? handlers, T arg)
    {
        if (handlers is null)
        {
            return;
        }

        try
        {
            handlers.Invoke(arg);
        }
        catch (Exception e)
        {
            try
            {
                HandlerFailed?.Invoke(e);
            }
            catch
            {
                // сам обработчик ошибок упал — дальше тишина, канал не трогаем
            }
        }
    }
}
