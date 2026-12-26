using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Supervisor.Remote;

/// <summary>
/// Подключённые удалённые клиенты (раздел 15): после успешного handshake соединение входит в реестр и получает
/// исходящие уведомления супервизора — <see cref="Forwarded"/> (<c>session/event</c>, <c>session/tasksChanged</c>,
/// <c>approval/request</c>), широковещательно всем. Источник — <see cref="RemoteTap"/>, ответвляющий кадры канала оболочки.
/// Клиент, который не успевает читать (переполнение очереди), закрывается — перезайдёт и догрузит историю.
/// Без включённого remote реестр пуст, ответвление ничего не стоит.
/// </summary>
public sealed class RemoteHub
{
    /// <summary>Что из канала оболочки нужно телефону: транскрипт, задачи стикера, запросы прав, реплика, вернувшаяся в инпут (R0.4).</summary>
    public static readonly string[] Forwarded = [Methods.SessionEvent, Methods.SessionTasksChanged, Methods.ApprovalRequest, Methods.SessionUserMessageReturned];

    private const string MethodKey = "\"method\":\"";

    private readonly object _gate = new();
    private readonly List<RemoteConnection> _clients = [];

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _clients.Count;
            }
        }
    }

    /// <summary>Снимок подключённых — для revoke и отключения всех.</summary>
    public IReadOnlyList<RemoteConnection> Clients
    {
        get
        {
            lock (_gate)
            {
                return [.. _clients];
            }
        }
    }

    public RemoteConnection? Find(string clientId) =>
        Clients.FirstOrDefault(c => string.Equals(c.ClientId, clientId, StringComparison.Ordinal));

    internal void Add(RemoteConnection connection)
    {
        lock (_gate)
        {
            _clients.Add(connection);
        }
    }

    internal void Remove(RemoteConnection connection)
    {
        lock (_gate)
        {
            _clients.Remove(connection);
        }
    }

    /// <summary>Кадр исходящего потока: событие сессии / задач / запрос апрува → всем клиентам; остальное игнорируется.</summary>
    public void Tap(string line)
    {
        if (Count == 0 || !Forwarded.Contains(MethodOf(line), StringComparer.Ordinal))
        {
            return;
        }

        try
        {
            if (RpcFraming.Decode(line) is { } message)
            {
                Broadcast(message);
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            // кадр пишет наш RpcWriter — битым не бывает; на всякий случай не роняем канал
        }
    }

    public void Broadcast(RpcMessage message)
    {
        foreach (var client in Clients)
        {
            if (!client.TryEnqueue(message))
            {
                _ = client.CloseAsync();
            }
        }
    }

    /// <summary><c>remote/disable</c> и смена настроек: закрыть все соединения — корректным Close-кадром каждому, параллельно; ждём, пока handshake завершится или истечёт таймаут.</summary>
    public Task CloseAllAsync() => Task.WhenAll(Clients.Select(c => c.CloseAsync()));

    /// <summary>Имя метода кадра без разбора JSON — у больших событий (результаты инструментов до 1 МБ) это дешевле.</summary>
    private static string? MethodOf(string line)
    {
        var start = line.IndexOf(MethodKey, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        start += MethodKey.Length;
        var end = line.IndexOf('"', start);
        return end < 0 ? null : line[start..end];
    }
}
