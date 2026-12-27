using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Sessions;
using CoreProvider = Rharness.Supervisor.Accounts.AccountProvider;
using CoreKind = Rharness.Supervisor.Accounts.AccountKind;
using CoreSource = Rharness.Supervisor.Accounts.AccountSource;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Фоновые микрозапросы модели для сессий (features 2.7 и 7.3, R0.5c) — реализация <see cref="ISessionTitler"/>: по аккаунту
/// сессии находит, куда и с каким ключом ходить (именованному аккаунту — магазин и секреты; native-ключ из env — как его
/// видит <see cref="ClaudeAccountProvider"/>; native OAuth — ключа у нас нет, молча null), выбирает маленькую модель из
/// списка аккаунта (кэш 10 минут; не вышло — модель сессии) и зовёт <see cref="TitleClient"/>. Ключ в исключения не попадает.
/// </summary>
public sealed class SessionTitler(KeyAccounts keys, IAccountProvider provider, IEnvironmentProvider environment) : ISessionTitler
{
    /// <summary>Системный промпт имени: коротко, на языке переписки, только имя.</summary>
    public const string TitleSystem = "Ты называешь чат-сессию человека с агентом. Верни только имя: не больше 6 слов, именным словосочетанием о том, что происходит в сессии (тема или задача), на языке переписки, без кавычек, без точки, без слова «сессия» и без пояснений.";

    /// <summary>Системный промпт саммари для переноса.</summary>
    public const string SummarySystem = "Переписка с агентом заканчивается: сессию передают в новую с чистым контекстом в том же рабочем каталоге. Составь краткое саммари для новой сессии: цель (что хотел человек), что уже сделано, что делать дальше, ключевые файлы и решения. Только саммари, без вступлений и предложений помощи.";

    public async Task<string?> SuggestTitleAsync(string accountId, string? sessionModel, string transcript, CancellationToken ct)
    {
        if (await ResolveAsync(accountId, ct).ConfigureAwait(false) is not { } access
            || await ModelAsync(accountId, access.Endpoint, access.Secret, sessionModel, ct).ConfigureAwait(false) is not { } model)
        {
            return null;
        }

        return await keys.Titles.CompleteAsync(access.Endpoint, access.Secret, model, TitleSystem, "Переписка:\n" + transcript, TitleClient.TitleMaxTokens, ct).ConfigureAwait(false);
    }

    public async Task<string?> SummarizeAsync(string accountId, string? sessionModel, string transcript, CancellationToken ct)
    {
        if (await ResolveAsync(accountId, ct).ConfigureAwait(false) is not { } access
            || await ModelAsync(accountId, access.Endpoint, access.Secret, sessionModel, ct).ConfigureAwait(false) is not { } model)
        {
            return null;
        }

        return await keys.Titles.CompleteAsync(access.Endpoint, access.Secret, model, SummarySystem, "Переписка:\n" + transcript, TitleClient.SummaryMaxTokens, ct).ConfigureAwait(false);
    }

    /// <summary>Куда и с чем идти: именованный apiKey-аккаунт (магазин + секреты) либо native-ключ из env; прочее — null.</summary>
    private async Task<(ProviderEndpoint Endpoint, string Secret)?> ResolveAsync(string accountId, CancellationToken ct)
    {
        if (keys.Store.Find(accountId) is { } stored)
        {
            return stored.Kind == CoreKind.ApiKey && stored.Provider is { } p && keys.Secrets.Get(stored.Id) is { } secret
                ? (ProviderEndpoints.For(p, ProviderEndpoints.EffectiveBaseUrl(p, stored.BaseUrl)), secret)
                : null;
        }

        var native = (await provider.DetectAsync(ct).ConfigureAwait(false)).FirstOrDefault(a => a.Id == accountId);
        if (native?.Source != CoreSource.Env)
        {
            return null; // OAuth — токен принадлежит Claude Code, не нам
        }

        // как ClaudeAccountProvider.Materialize: ANTHROPIC_API_KEY (x-api-key) иначе ANTHROPIC_AUTH_TOKEN (Bearer), адрес — ANTHROPIC_BASE_URL
        var apiKey = environment.GetEnvironmentVariable(ClaudeAccountProvider.ApiKeyVariable);
        var token = environment.GetEnvironmentVariable(ClaudeAccountProvider.AuthTokenVariable);
        var secret2 = apiKey is { Length: > 0 } ? apiKey : token;
        if (string.IsNullOrEmpty(secret2))
        {
            return null;
        }

        var baseUrl = ProviderEndpoints.EffectiveBaseUrl(CoreProvider.Anthropic, environment.GetEnvironmentVariable(ClaudeAccountProvider.BaseUrlVariable));
        return (new ProviderEndpoint(CoreProvider.Anthropic, baseUrl, ProviderEndpoints.AnthropicModelsPath, AnthropicFamily: true, Bearer: apiKey is not { Length: > 0 }), secret2);
    }

    /// <summary>Маленькая модель из списка аккаунта (кэш → провайдер → кэш); список не достался или ничего не подошло — модель сессии.</summary>
    private async Task<string?> ModelAsync(string accountId, ProviderEndpoint endpoint, string secret, string? fallback, CancellationToken ct)
    {
        IReadOnlyList<ProviderModel> models;
        if (keys.Providers.TryGetCached(accountId, out var cached, out _))
        {
            models = cached;
        }
        else
        {
            try
            {
                models = await keys.Providers.ListModelsAsync(endpoint, secret, ct).ConfigureAwait(false);
                keys.Providers.Remember(accountId, models, DateTimeOffset.UtcNow);
            }
            catch (Exception)
            {
                return fallback; // списка нет — не беда, спросим модель сессии
            }
        }

        // адрес на Z.ai / Zhipu — список glm-*, хоть аккаунт и числится anthropic-семейством
        var family = UsageClient.ZaiOrigin(endpoint.BaseUrl) is not null ? CoreProvider.Zai : endpoint.Provider;
        return TitleClient.PickModel(family, models) ?? fallback;
    }
}
