using Rharness.Client;

namespace Rharness.Presentation;

/// <summary>
/// Создать подключённый к супервизору клиент (spawn + <c>initialize</c>) — единственная точка, где view-model
/// сталкивается с процессами. Тесты дают своего клиента на <see cref="InMemoryTransport"/>, Desktop — <see cref="SpawnSupervisorFactory"/>.
/// </summary>
public interface ISupervisorFactory
{
    /// <exception cref="SupervisorNotFoundException">Потомок не найден (реальная фабрика).</exception>
    /// <exception cref="Client.ChannelClosedException">Канал оборвался до ответа на initialize.</exception>
    Task<SupervisorClient> CreateAsync(CancellationToken ct = default);
}

/// <summary>Реальная фабрика: находит <c>rharness-supervisor.exe</c> локатором, спавнит потомком, делает handshake.</summary>
/// <param name="locator">Где искать exe; null — настройка, переменные окружения, папка оболочки.</param>
public sealed class SpawnSupervisorFactory(ISupervisorLocator? locator = null) : ISupervisorFactory
{
    public async Task<SupervisorClient> CreateAsync(CancellationToken ct = default)
    {
        var client = SupervisorClient.Spawn(locator);
        try
        {
            await client.ConnectAsync(ct).ConfigureAwait(false);
            return client;
        }
        catch
        {
            await client.DisposeAsync().ConfigureAwait(false); // не оставлять потомка висеть
            throw;
        }
    }
}
