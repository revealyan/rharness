using Rharness.Supervisor.Accounts;
using CoreAccount = Rharness.Supervisor.Accounts.AccountInfo;
using WireAccount = Rharness.Protocol.AccountInfo;

namespace Rharness.Supervisor.Host;

/// <summary>Аккаунт в кэше: что нашёл detect и итог последней проверки (пояснение микрозапроса).</summary>
public sealed record CachedAccount(CoreAccount Account, string? StatusDetail);

/// <summary>
/// Что супервизор знает об аккаунтах сейчас — кэш «id → последний статус» для <c>accounts/list</c>
/// (docs/protocol.md, раздел 3). Detect задаёт, какие аккаунты у харнеса есть (итог прошлой проверки сохраняется),
/// validate записывает результат микрозапроса. Живёт в памяти процесса: пуст, пока не вызван detect.
/// </summary>
public sealed class AccountCache
{
    private readonly object _gate = new();
    private readonly Dictionary<string, CachedAccount> _accounts = new(StringComparer.Ordinal);

    /// <summary>Все известные аккаунты в DTO протокола — результат <c>accounts/list</c> и <c>accounts/detect</c>.</summary>
    public IReadOnlyList<WireAccount> List()
    {
        lock (_gate)
        {
            return _accounts.Values.Select(ToInfo).ToArray();
        }
    }

    /// <summary>Аккаунт по id или null — <c>ACCOUNT_NOT_FOUND</c>.</summary>
    public CachedAccount? Find(string accountId)
    {
        lock (_gate)
        {
            return _accounts.GetValueOrDefault(accountId);
        }
    }

    /// <summary>
    /// Detect: аккаунты харнеса теперь такие — появившиеся входят, пропавшие забываются, аккаунты других харнесов не трогаются.
    /// <paramref name="keepStatus"/> — сохранить итог прошлой проверки тех же id (сбрасываем после входа: ключи могли смениться).
    /// </summary>
    public void Remember(string harness, IEnumerable<CoreAccount> detected, bool keepStatus)
    {
        lock (_gate)
        {
            var previous = new Dictionary<string, CachedAccount>(StringComparer.Ordinal);
            foreach (var id in _accounts.Where(p => IsHarness(p.Value.Account, harness)).Select(p => p.Key).ToArray())
            {
                previous[id] = _accounts[id];
                _accounts.Remove(id);
            }

            foreach (var account in detected)
            {
                var old = keepStatus ? previous.GetValueOrDefault(account.Id) : null;
                _accounts[account.Id] = new CachedAccount(
                    old is null ? account : account with { Status = old.Account.Status },
                    old?.StatusDetail);
            }
        }
    }

    /// <summary>Validate: статус и пояснение микрозапроса; незнакомый id (аккаунт исчез между detect и validate) — ничего.</summary>
    public void Update(string accountId, AccountValidation validation)
    {
        lock (_gate)
        {
            if (_accounts.TryGetValue(accountId, out var known))
            {
                _accounts[accountId] = new CachedAccount(known.Account with { Status = validation.Status }, validation.Detail);
            }
        }
    }

    private static bool IsHarness(CoreAccount account, string harness) =>
        string.Equals(account.Harness, harness, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Ядро → протокол: kind/source/status — те же enum по значению; найденный аккаунт всегда <c>native</c>.
    /// ? решение дочки: в <c>detail</c> протокола одно поле — источник (путь родного конфига, имя переменной),
    /// маску секрета (<c>SecretMask</c>) и пояснение последней проверки склеиваем через « · »: отдельного поля
    /// под маску в протоколе нет, а секрет целиком канал не пересекает.
    /// </summary>
    internal static WireAccount ToInfo(CachedAccount cached)
    {
        var parts = new[] { cached.Account.Detail, cached.Account.SecretMask, cached.StatusDetail }
            .Where(part => !string.IsNullOrEmpty(part));
        return new WireAccount(
            cached.Account.Id,
            cached.Account.Harness,
            cached.Account.Name,
            Protocol.AccountKind.Native,
            (Protocol.AccountStatus)cached.Account.Status,
            parts.Any() ? string.Join(" · ", parts) : null,
            (Protocol.AccountSource)cached.Account.Source);
    }
}
