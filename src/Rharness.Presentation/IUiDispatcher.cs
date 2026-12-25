namespace Rharness.Presentation;

/// <summary>
/// Выполнить действие в потоке UI. События канала приходят в потоке чтения <c>RpcConnection</c>, результаты await —
/// в пуле потоков; всё, что меняет свойства и коллекции view-model, идёт через <see cref="Post"/>, чтобы UI
/// (Avalonia) видел изменения только из своего потока. Порядок вызовов внутри одного потока-источника сохраняется.
/// </summary>
public interface IUiDispatcher
{
    /// <summary>Ставит действие в очередь потока UI, не блокируя вызывающего (поток чтения ждать не должен).</summary>
    void Post(Action action);
}

/// <summary>
/// Синхронный dispatcher: выполняет действие прямо в вызывающем потоке. Для тестов (без окна) и headless-запуска —
/// после барьера «запрос-ответ» все отправленные раньше уведомления уже обработаны, ничего не висит в очереди.
/// Desktop подставляет свой, поверх <c>Dispatcher.UIThread.Post</c>.
/// </summary>
public sealed class SynchronousDispatcher : IUiDispatcher
{
    private SynchronousDispatcher()
    {
    }

    /// <summary>Единственный экземпляр — состояния нет.</summary>
    public static SynchronousDispatcher Instance { get; } = new();

    public void Post(Action action) => action();
}
