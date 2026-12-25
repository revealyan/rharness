namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Кэш списка моделей по id аккаунта — 10 минут (как реестр MCP у Perimeter). Сбрасывается при смене ключа или base URL
/// (<c>accounts/update</c>) и при удалении аккаунта; <c>refresh</c> в <c>accounts/models</c> идёт мимо кэша.
/// </summary>
public sealed partial class ProviderClient
{
    public static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(10);

    private readonly object _cacheGate = new();
    private readonly Dictionary<string, (DateTimeOffset FetchedAt, IReadOnlyList<ProviderModel> Models)> _cache = new(StringComparer.Ordinal);

    /// <summary>Свежий (моложе <see cref="CacheTtl"/>) список по id аккаунта.</summary>
    public bool TryGetCached(string accountId, out IReadOnlyList<ProviderModel> models, out DateTimeOffset fetchedAt)
    {
        lock (_cacheGate)
        {
            if (_cache.TryGetValue(accountId, out var entry) && DateTimeOffset.UtcNow - entry.FetchedAt < CacheTtl)
            {
                (models, fetchedAt) = (entry.Models, entry.FetchedAt);
                return true;
            }

            models = [];
            fetchedAt = default;
            return false;
        }
    }

    public void Remember(string accountId, IReadOnlyList<ProviderModel> models, DateTimeOffset fetchedAt)
    {
        lock (_cacheGate)
        {
            _cache[accountId] = (fetchedAt, models);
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
