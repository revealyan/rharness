using Rharness.Protocol;
using Rharness.Supervisor.Accounts;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Фоновый опрос лимитов (R0.8c, features 1.24): каждые <see cref="Period"/> — для аккаунтов, у которых есть живая сессия
/// <b>и</b> о которых хотя бы раз спросили <c>accounts/usage</c> (<see cref="AccountsMethods.IsUsageWatched"/>), — свежие
/// окна (мимо кэша) и уведомление <c>accounts/usageChanged</c>. Ставится в composition root (<see cref="Start"/>), снимается
/// при выходе (<see cref="DisposeAsync"/>). Ошибка опроса — тоже результат (<c>error</c> в <c>usage</c>), канал не рвёт.
/// ? решение дочки: опрашиваем только «спрошенные» аккаунты — иначе дёргали бы троттлируемый REST подписки Claude
/// (~5 запросов на токен) без нужды; 10 минут — безопасный интервал для обоих провайдеров.
/// </summary>
public sealed class UsageMonitor(
    AccountsMethods accounts,
    Func<IEnumerable<string>> liveAccountIds,
    OutboundCalls outbound,
    TimeSpan? period = null) : IAsyncDisposable
{
    public static readonly TimeSpan Period = TimeSpan.FromMinutes(10);

    private readonly CancellationTokenSource _stop = new();

    private Task? _loop;

    public bool IsRunning => _loop is not null;

    /// <summary>Запускает цикл; повторный вызов — ничего.</summary>
    public void Start() => _loop ??= RunAsync(_stop.Token);

    /// <summary>Один опрос (вызывается циклом; в тестах — напрямую): живые + спрошенные аккаунты, без повторов.</summary>
    public async Task PollAsync(CancellationToken ct)
    {
        foreach (var accountId in liveAccountIds().Where(accounts.IsUsageWatched).Distinct(StringComparer.Ordinal))
        {
            try
            {
                var usage = await accounts.UsageAsync(new(accountId, Refresh: true), ct).ConfigureAwait(false);
                await outbound.NotifyUsageChangedAsync(new(accountId, usage), ct).ConfigureAwait(false);
            }
            catch (RpcException)
            {
                // аккаунт исчез между сессией и опросом — ACCOUNT_NOT_FOUND; следующая сессия спросит сама
            }
        }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(period ?? Period);
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                try
                {
                    await PollAsync(ct).ConfigureAwait(false);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // незавершённый опрос не должен глушить цикл навсегда — следующий тик попробует снова
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // выход супервизора
        }
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        if (_loop is not null)
        {
            try
            {
                await _loop.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // ожидаемо при остановке
            }
        }

        _loop = null;
        _stop.Dispose();
    }
}
