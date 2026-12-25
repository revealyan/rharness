using System.Collections.Concurrent;
using Rharness.Client;

namespace Rharness.Presentation.Tests;

/// <summary>
/// Фабрика клиента на фиктивном супервизоре: <see cref="SupervisorClient"/> поверх <see cref="InMemoryTransport"/>,
/// с handshake. Считает, сколько раз подключались (Reconnect).
/// </summary>
internal sealed class FakeSupervisorFactory(FakeSupervisor supervisor) : ISupervisorFactory
{
    public int Created { get; private set; }

    public async Task<SupervisorClient> CreateAsync(CancellationToken ct = default)
    {
        Created++;
        var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ct);
        return client;
    }
}

/// <summary>Фабрика, которая не может подключить — текст ошибки должен попасть в ConnectionError.</summary>
internal sealed class ThrowingFactory(string message) : ISupervisorFactory
{
    public Task<SupervisorClient> CreateAsync(CancellationToken ct = default) => throw new InvalidOperationException(message);
}

/// <summary>
/// Dispatcher, который складывает действия в очередь: проверяет, что view-model действительно ходит через
/// <see cref="IUiDispatcher"/> (до <see cref="Drain"/> ничего не меняется), как в реальном UI-потоке.
/// </summary>
internal sealed class QueuedDispatcher : IUiDispatcher
{
    private readonly ConcurrentQueue<Action> _queue = new();

    public int Pending => _queue.Count;

    public void Post(Action action) => _queue.Enqueue(action);

    public void Drain()
    {
        while (_queue.TryDequeue(out var action))
        {
            action();
        }
    }
}
