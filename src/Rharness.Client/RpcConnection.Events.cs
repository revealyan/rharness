namespace Rharness.Client;

/// <summary>События самого канала (не протокола): что не удалось разобрать или обработать — в лог оболочки.</summary>
public sealed partial class RpcConnection
{
    /// <summary>Исключение в обработчике события или сбой I/O канала — канал продолжает работу.</summary>
    public event Action<Exception>? HandlerFailed;

    /// <summary>Строка канала, которая не разбирается как сообщение (не JSON, не объект) — в лог.</summary>
    public event Action<string>? InvalidFrame;

    // События поднимаются в потоке цикла чтения; исключение обработчика глотается здесь, чтобы не рвать канал.
    // Подписчики вызываются по одному: упавший не должен лишать остальных (и ожидающих ответов) своей очереди.
    private void Raise<T>(Action<T>? handlers, T arg)
    {
        if (handlers is null)
        {
            return;
        }

        foreach (var handler in handlers.GetInvocationList().Cast<Action<T>>())
        {
            try
            {
                handler(arg);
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
}
