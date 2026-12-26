using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Процессы и порты сессий (features 3.8, R0.6): разовые <c>process/list</c> / <c>ports/list</c> (без <c>sessionId</c> — все живые
/// сессии, строки несут <c>sessionId</c>) и подписка <c>process/watch</c> — снимки приходят уведомлениями <c>process/snapshot</c>
/// (<see cref="SupervisorClient.ProcessSnapshot"/>) каждые <c>intervalMs</c> (минимум 1000, по умолчанию 2000), <c>process/unwatch</c>
/// останавливает. Не Windows — NOT_SUPPORTED.
/// </summary>
public sealed class ProcessesApi(RpcConnection connection)
{
    /// <summary>Дерево потомков харнеса (сам харнес + bash, dev-серверы, git…) плоским списком; дерево строит оболочка по <c>parentPid</c>.</summary>
    public Task<ProcessListResult> ListAsync(string? sessionId = null, CancellationToken ct = default) =>
        connection.CallAsync<ProcessListResult>(Methods.ProcessList, new SessionFilterParams(sessionId).ToJson(), ct);

    /// <summary>Слушающие TCP/UDP-порты, чьи владельцы — процессы из деревьев.</summary>
    public Task<PortsListResult> PortsAsync(string? sessionId = null, CancellationToken ct = default) =>
        connection.CallAsync<PortsListResult>(Methods.PortsList, new SessionFilterParams(sessionId).ToJson(), ct);

    /// <summary>Подписка на снимки; повторный вызов меняет интервал. Ошибки: SESSION_NOT_FOUND, NOT_SUPPORTED.</summary>
    public Task WatchAsync(string sessionId, int? intervalMs = null, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.ProcessWatch, new ProcessWatchParams(sessionId, intervalMs).ToJson(), ct);

    /// <summary>Остановить подписку — идемпотентно.</summary>
    public Task UnwatchAsync(string sessionId, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.ProcessUnwatch, new ProcessUnwatchParams(sessionId).ToJson(), ct);
}
