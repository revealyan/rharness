using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Цикл stdio хоста child (АДР-002): асинхронно читает строки stdin, раскладывает через <see cref="RpcFraming"/>, отдаёт роутеру;
/// всё исходящее пишет через единственный <see cref="RpcWriter"/>. Битая строка → -32700, не объект → -32600 (id неизвестен);
/// пустые строки игнорируются. Ответы оболочки на наши запросы (id без method) уходят в <see cref="OutboundCalls"/>.
/// Обработчик не блокирует чтение: долгий запрос не мешает следующему («порядок ответов не гарантирован», раздел 1).
/// Конец stdin — корректный выход: дождаться незавершённых обработчиков. I/O — TextReader/TextWriter снаружи, чтобы гонять на строках.
/// stderr — только лог.
/// R0.8c: второй путь выхода — <see cref="ShutdownSignal"/> (<c>supervisor/shutdown</c>): stdin больше не читаем, дожидаемся
/// обработчиков (ответ на shutdown уходит первым) и возвращаем код сигнала; чтение stdin, оставшееся висеть, умирает вместе с процессом.
/// </summary>
public sealed class RpcHost
{
    /// <summary>Код выхода после конца stdin (раздел 1) и после <c>supervisor/shutdown</c>.</summary>
    public const int ExitCodeEof = 0;

    /// <summary>Код выхода после ответа -32001: канал закрывается (раздел 2).</summary>
    public const int ExitCodeProtocolMismatch = 3;

    // обработчики держим в списке до конца stdin, чтобы дождаться их; черновые задачи вычищаем, когда список разросся
    private const int PendingPruneThreshold = 64;

    private readonly object _pendingGate = new();
    private readonly List<Task> _pending = [];
    private readonly TextReader _input;
    private readonly RpcWriter _writer;
    private readonly MethodRouter _router;
    private readonly OutboundCalls _outbound;
    private readonly TextWriter? _log;
    private readonly ShutdownSignal _shutdown;

    /// <param name="shutdown">Сигнал выхода; null — свой (хост без <c>supervisor/shutdown</c> всё равно умеет выходить по сигналу).</param>
    public RpcHost(TextReader input, RpcWriter writer, MethodRouter router, OutboundCalls outbound, TextWriter? log = null, ShutdownSignal? shutdown = null)
    {
        _input = input;
        _writer = writer;
        _router = router;
        _outbound = outbound;
        _log = log;
        _shutdown = shutdown ?? new ShutdownSignal();
    }

    /// <summary>Читает stdin до конца (или до -32001, или до сигнала выхода) и возвращает код выхода процесса.</summary>
    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        var reading = ReadLoopAsync(ct);
        var finished = await Task.WhenAny(reading, _shutdown.Completion).ConfigureAwait(false);
        if (finished == reading)
        {
            return await reading.ConfigureAwait(false);
        }

        // выход запросили изнутри: строку, которая могла прийти, не разбираем; обработчики доделывают — ответ на shutdown уже пишется
        await FinishAsync().ConfigureAwait(false);
        return await _shutdown.Completion.ConfigureAwait(false);
    }

    private async Task<int> ReadLoopAsync(CancellationToken ct)
    {
        while (true)
        {
            var line = await _input.ReadLineAsync(ct).ConfigureAwait(false);
            if (line is null || _shutdown.IsRequested)
            {
                await FinishAsync().ConfigureAwait(false);
                return ExitCodeEof;
            }

            // заполнитель — до того, как обработчик начал работать: сигнал выхода (shutdown) ставится внутри обработчика,
            // и FinishAsync не должен проскочить мимо ответа, который ещё пишется асинхронно
            _ = RunTrackedAsync(Register(), () => DispatchLine(line, ct));

            // состояние handshake роутер меняет синхронно — до первого await в обработчике initialize
            if (_router.State == HandshakeState.VersionMismatch)
            {
                await FinishAsync().ConfigureAwait(false);
                return ExitCodeProtocolMismatch;
            }
        }
    }

    /// <summary>Задача-заполнитель в списке незавершённых обработчиков; завершается вместе с обработчиком.</summary>
    private TaskCompletionSource Register()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_pendingGate)
        {
            _pending.Add(completion.Task);
            if (_pending.Count > PendingPruneThreshold)
            {
                _pending.RemoveAll(t => t.IsCompleted);
            }
        }

        return completion;
    }

    private static async Task RunTrackedAsync(TaskCompletionSource completion, Func<Task> work)
    {
        try
        {
            await work().ConfigureAwait(false);
            completion.TrySetResult();
        }
        catch (Exception e)
        {
            completion.TrySetException(e);
        }
    }

    private Task DispatchLine(string line, CancellationToken ct)
    {
        RpcMessage? message;
        try
        {
            message = RpcFraming.Decode(line);
        }
        catch (JsonException)
        {
            Log($"битая строка канала: {line}");
            return WriteSafeAsync(RpcMessage.Failure(null, RpcError.ParseError()), "ответ -32700", ct);
        }
        catch (InvalidOperationException)
        {
            Log($"кадр не JSON-объект: {line}");
            return WriteSafeAsync(RpcMessage.Failure(null, RpcError.InvalidRequest()), "ответ -32600", ct);
        }

        if (message is null)
        {
            return Task.CompletedTask;
        }

        // id без method — ответ оболочки на наш исходящий запрос
        if (message.Id is not null && message.Method is null)
        {
            if (!_outbound.HandleResponse(message))
            {
                Log($"ответ на неизвестный запрос id={message.Id}");
            }

            return Task.CompletedTask;
        }

        return RouteAndRespondAsync(message, ct);
    }

    private async Task RouteAndRespondAsync(RpcMessage message, CancellationToken ct)
    {
        try
        {
            var response = await _router.HandleAsync(message, ct).ConfigureAwait(false);
            if (response is not null)
            {
                await _writer.WriteAsync(response, ct).ConfigureAwait(false);
            }
        }
        catch (Exception e)
        {
            if (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                Log($"ошибка обработки {message.Method}: {e.Message}");
            }
        }
    }

    private async Task WriteSafeAsync(RpcMessage response, string what, CancellationToken ct)
    {
        try
        {
            await _writer.WriteAsync(response, ct).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Log($"{what}: {e.Message}");
        }
    }

    /// <summary>Снимок незавершённых под замком: параллельный FinishAsync (EOF и сигнал одновременно) не мешает.</summary>
    private async Task FinishAsync()
    {
        Task[] pending;
        lock (_pendingGate)
        {
            pending = [.. _pending];
            _pending.Clear();
        }

        await Task.WhenAll(pending).ConfigureAwait(false);
    }

    private void Log(string message) => _log?.WriteLine($"rharness-supervisor: {message}");
}
