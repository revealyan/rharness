namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Кэш лимитов по id аккаунта — 5 минут (ответ владельца 11: окна «5 часов / неделя», polls не чаще). Неудача кэшируется
/// тоже: сеть лежит — не дёргаем провайдера на каждый показ виджета. <c>refresh</c> в <c>accounts/usage</c> идёт мимо кэша;
/// смена ключа, адреса или удаление аккаунта (<c>accounts/update|delete</c>) его сбрасывает. Запись в кэш — это ещё и
/// «об этом аккаунте спрашивали»: фоновый опрос (UsageMonitor) берёт только такие.
/// </summary>
public sealed partial class UsageClient
{
    public static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);

    private readonly object _cacheGate = new();

    private readonly Dictionary<string, (DateTimeOffset At, PlanUsage Usage)> _cache = new(StringComparer.Ordinal);

    /// <summary>Аккаунт хотя бы раз спрашивали через <c>accounts/usage</c> (запись есть, свежая или нет).</summary>
    public bool IsKnown(string accountId)
    {
        lock (_cacheGate)
        {
            return _cache.ContainsKey(accountId);
        }
    }

    /// <summary>Свежий (моложе <see cref="CacheTtl"/>) результат по id аккаунта.</summary>
    public bool TryGetCached(string accountId, DateTimeOffset now, out PlanUsage usage)
    {
        lock (_cacheGate)
        {
            if (_cache.TryGetValue(accountId, out var entry) && now - entry.At < CacheTtl)
            {
                usage = entry.Usage;
                return true;
            }

            usage = PlanUsage.NoSource;
            return false;
        }
    }

    public void Remember(string accountId, PlanUsage usage)
    {
        lock (_cacheGate)
        {
            _cache[accountId] = (usage.FetchedAt ?? DateTimeOffset.UtcNow, usage);
        }
    }

    public void Forget(string accountId)
    {
        lock (_cacheGate)
        {
            _cache.Remove(accountId);
        }
    }
}
