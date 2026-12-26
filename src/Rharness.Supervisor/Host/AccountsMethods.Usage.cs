using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using CoreProvider = Rharness.Supervisor.Accounts.AccountProvider;
using CoreKind = Rharness.Supervisor.Accounts.AccountKind;
using CoreSource = Rharness.Supervisor.Accounts.AccountSource;
using WireSource = Rharness.Protocol.UsageSource;

namespace Rharness.Supervisor.Host;

/// <summary>
/// R0.8c: <c>accounts/usage</c> — лимиты плана аккаунта (features 1.24). Источник по аккаунту: именованный ключ Z.ai →
/// квота Z.ai по ключу из секретов; native OAuth (<c>claude:oauth</c>) и именованный native → REST подписки Claude по
/// access-токену из <c>~/.claude/.credentials.json</c> (читаем только здесь и только по запросу, в лог — никогда);
/// native-ключ из env → Z.ai, если <c>ANTHROPIC_BASE_URL</c> указывает на Z.ai / Zhipu, иначе источника нет (ключ
/// Anthropic API — окна видит только сам харнес). Кэш 5 минут (<see cref="UsageClient"/>), <c>refresh</c> — мимо;
/// неудача — <c>error</c> в результате, а не исключение. Неизвестный аккаунт — <c>ACCOUNT_NOT_FOUND</c>.
/// </summary>
public sealed partial class AccountsMethods
{
    public async Task<AccountsUsageResult> UsageAsync(AccountsUsageParams parms, CancellationToken ct)
    {
        var accountId = ResourceErrors.Require(parms.AccountId, "accountId");
        if (!parms.Refresh && keyAccounts.Usage.TryGetCached(accountId, DateTimeOffset.UtcNow, out var cached))
        {
            return ToWire(accountId, cached);
        }

        var usage = await FetchUsageAsync(accountId, ct);
        if (usage.Source != UsageProvider.None)
        {
            keyAccounts.Usage.Remember(accountId, usage); // заодно отметка «об этом аккаунте спрашивали» — для фонового опроса
        }

        return ToWire(accountId, usage);
    }

    /// <summary>Об этом аккаунте спрашивали лимиты — фоновый опрос (UsageMonitor) обновляет только таких.</summary>
    public bool IsUsageWatched(string accountId) => keyAccounts.Usage.IsKnown(accountId);

    private async Task<PlanUsage> FetchUsageAsync(string accountId, CancellationToken ct)
    {
        if (keyAccounts.Store.Find(accountId) is { } stored)
        {
            return stored.Kind == CoreKind.ApiKey ? await UsageOfKeyAsync(stored, ct) : await UsageOfOAuthAsync(ct);
        }

        await EnsureNativeCachedAsync(ct);
        if (cache.Find(accountId) is not { } native)
        {
            throw ResourceErrors.AccountNotFound(accountId);
        }

        return native.Account.Source == CoreSource.Config ? await UsageOfOAuthAsync(ct) : await UsageOfEnvKeyAsync(ct);
    }

    private async Task<PlanUsage> UsageOfKeyAsync(AccountRecord stored, CancellationToken ct)
    {
        var baseUrl = ProviderEndpoints.EffectiveBaseUrl(RequireProvider(stored), stored.BaseUrl);
        if (UsageClient.ZaiOrigin(baseUrl) is not { } origin)
        {
            return PlanUsage.NoSource;
        }

        return keyAccounts.Secrets.Get(stored.Id) is { } key
            ? await keyAccounts.Usage.FetchZaiAsync(origin, key, ct)
            : new PlanUsage(null, null, UsageProvider.Zai, DateTimeOffset.UtcNow, "Ключ не найден — создайте аккаунт заново.");
    }

    private async Task<PlanUsage> UsageOfEnvKeyAsync(CancellationToken ct)
    {
        var baseUrl = ProviderEndpoints.EffectiveBaseUrl(CoreProvider.Anthropic, environment.GetEnvironmentVariable(ClaudeAccountProvider.BaseUrlVariable));
        return UsageClient.ZaiOrigin(baseUrl) is { } origin && FindEnvKey() is { } key
            ? await keyAccounts.Usage.FetchZaiAsync(origin, key.Value, ct)
            : PlanUsage.NoSource;
    }

    /// <summary>Access-токен читаем заново на каждый запрос: Claude Code обновляет его в файле сам (~60 мин); протухший — не дёргаем провайдера.</summary>
    private async Task<PlanUsage> UsageOfOAuthAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var token = new ClaudeCredentialReader(keyAccounts.FileSystem).FindOAuthAccessToken(ClaudeConfigPaths.Resolve(environment));
        if (token is null)
        {
            return new PlanUsage(null, null, UsageProvider.Oauth, now, "Вход через OAuth не найден в родном конфиге Claude Code.");
        }

        if (token.IsExpired(now))
        {
            return new PlanUsage(null, null, UsageProvider.Oauth, now, "Токен Claude Code истёк — откройте Claude Code, он обновит его сам.");
        }

        var version = catalog.Find(provider.Harness)?.Version ?? SupervisorInfo.Version;
        return await keyAccounts.Usage.FetchOAuthAsync(token.Value, version, ct);
    }

    private static AccountsUsageResult ToWire(string accountId, PlanUsage usage) => new(
        accountId,
        usage.FiveHour is { } five ? new UsageWindow(five.UsedPct, five.ResetsAt, five.Utilization) : null,
        usage.Weekly is { } weekly ? new UsageWindow(weekly.UsedPct, weekly.ResetsAt, weekly.Utilization) : null,
        (WireSource)usage.Source,
        usage.FetchedAt?.UtcDateTime,
        usage.Error);
}
