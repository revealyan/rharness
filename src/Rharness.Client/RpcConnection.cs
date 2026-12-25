using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Диспетчер JSON-RPC 2.0 поверх транспорта (docs/protocol.md): исходящие запросы со своим счётчиком id и ожиданием
/// по id (<see cref="TaskCompletionSource{TResult}"/>, таймаут); входящие ответы, запросы и уведомления — цикл чтения
/// в <see cref="RpcConnection.Reading"/>. Порядок ответов не гарантирован (раздел 1) — ничего не ждётся в порядке.
/// Нетипизирован: params/result — <see cref="JsonElement"/>; типизированные методы — ресурсные классы <see cref="SupervisorClient"/>.
/// </summary>
/// <param name="transport">Канал; подменяется фейком (<see cref="InMemoryTransport"/>) в тестах.</param>
/// <param name="defaultTimeout">Ожидание ответа по умолчанию — <see cref="RpcTimeouts.Default"/>.</param>
public sealed partial class RpcConnection(IDuplexTransport transport, TimeSpan? defaultTimeout = null) : IAsyncDisposable
{
    private readonly Dictionary<long, TaskCompletionSource<JsonElement?>> _pending = new();
    private readonly CancellationTokenSource _stop = new();
    private long _nextId;
    private int _disposed;
    private Task _loop = Task.CompletedTask;

    /// <summary>Ожидание ответа по умолчанию; долгие методы передают своё (<see cref="RpcTimeouts.Long"/>).</summary>
    public TimeSpan DefaultTimeout { get; } = defaultTimeout ?? RpcTimeouts.Default;

    /// <summary>Транспорт под каналом — для диагностики и подмены в тестах.</summary>
    public IDuplexTransport Transport { get; } = transport;

    /// <summary>Супервизор вышел: код выхода, хвост stderr.</summary>
    public Task<TransportClosed> Closed => Transport.Closed;

    /// <summary>
    /// Запрос и ожидание ответа по id (id — целые, счётчик свой). Ошибка супервизора → <see cref="RpcException"/>
    /// (-32001 → <see cref="ProtocolVersionMismatchException"/>); нет ответа за таймаут → <see cref="TimeoutException"/>;
    /// канал оборвался → <see cref="ChannelClosedException"/>. <c>result: null</c> возвращается как null.
    /// </summary>
    public async Task<JsonElement?> RequestAsync(string method, JsonElement parms, CancellationToken ct = default, TimeSpan? timeout = null)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) == 1, this);
        var id = Interlocked.Increment(ref _nextId);
        var waiter = new TaskCompletionSource<JsonElement?>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_pending)
        {
            _pending[id] = waiter;
        }

        try
        {
            await Transport.WriteAsync(RpcFraming.Encode(RpcMessage.Request(id, method, parms)), ct).ConfigureAwait(false);
            return await waiter.Task.WaitAsync(timeout ?? DefaultTimeout, ct).ConfigureAwait(false);
        }
        finally
        {
            // поздний ответ или сбой записи: id больше не ждут, ответ будет проигнорирован
            lock (_pending)
            {
                _pending.Remove(id);
            }
        }
    }

    /// <summary>
    /// Решение по запросу прав — отдельным методом <c>approval/respond</c> (раздел 5), а не результатом запроса:
    /// супервизор сможет ответить ошибкой (APPROVAL_EXPIRED → «просрочено → отказано»).
    /// </summary>
    public Task<JsonElement?> RespondApprovalAsync(string approvalId, ApprovalDecision decision, CancellationToken ct = default) =>
        RequestAsync(Methods.ApprovalRespond, ToJson(new ApprovalRespondParams(approvalId, decision)), ct);

    /// <summary>Останавливает цикл чтения (ожидающие получают <see cref="ChannelClosedException"/>) и закрывает транспорт.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _stop.Cancel();
        try
        {
            await _loop.ConfigureAwait(false);
        }
        catch
        {
            // цикл чтения упал раньше — ошибка уже отдана в HandlerFailed
        }

        await Transport.DisposeAsync().ConfigureAwait(false);
        _stop.Dispose();
    }

    private static JsonElement ToJson<T>(T value) => JsonSerializer.SerializeToElement(value, TypeInfo<T>());

    private static JsonTypeInfo<T> TypeInfo<T>() =>
        ProtocolJson.Wire.GetTypeInfo(typeof(T)) as JsonTypeInfo<T>
        ?? throw new InvalidOperationException($"Тип {typeof(T).Name} не зарегистрирован в ProtocolJson.");
}
