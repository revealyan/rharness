namespace Rharness.Supervisor.Processes;

/// <summary>
/// Одна подписка <c>process/watch</c>: интервал снимков и остановка (токен цикла). Цикл — SessionManager.Watch.cs;
/// остановка — <c>process/unwatch</c>, закрытие сессии, смерть харнеса или конец канала. Пока подписок нет — ни одного
/// таймера в супервизоре (бюджет АДР-004: 0 % CPU в простое).
/// </summary>
public sealed class ProcessWatch(int intervalMs) : IDisposable
{
    private readonly CancellationTokenSource _stop = new();

    /// <summary>Интервал между снимками, мс — уже в пределах [<see cref="SessionManager.MinWatchIntervalMs"/>, максимума].</summary>
    public int IntervalMs { get; } = intervalMs;

    /// <summary>Токен цикла: отменяется остановкой.</summary>
    public CancellationToken Token => _stop.Token;

    public bool IsStopped => _stop.IsCancellationRequested;

    public void Stop()
    {
        try
        {
            _stop.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // уже освобождена — ничего останавливать
        }
    }

    public void Dispose() => _stop.Dispose();
}
