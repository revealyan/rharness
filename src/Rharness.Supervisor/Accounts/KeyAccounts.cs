using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Блок именованных аккаунтов целиком (features 4.1–4.13): метаданные (<see cref="AccountStore"/>), секреты
/// (<see cref="ISecretStore"/>), база харнесов (<see cref="HarnessDefaults"/>), HTTP к провайдерам
/// (<see cref="ProviderClient"/>) и материализация (<see cref="AccountMaterializer"/>) — одни и те же экземпляры,
/// поэтому кэши магазина и моделей общие. Собирается в composition root одним объектом и уходит в Host.AccountsMethods
/// (<c>accounts/*</c>, <c>defaults/*</c>) и SessionManager (запуск под аккаунтом, база по умолчанию).
/// Native-аккаунты — не здесь, а в ClaudeAccountProvider + AccountCache.
/// </summary>
public sealed class KeyAccounts
{
    public KeyAccounts(IFileSystem fileSystem, IPathProvider paths, ISecretStore secrets, Func<HttpClient> httpClientFactory)
    {
        FileSystem = fileSystem;
        Secrets = secrets;
        Paths = new AccountPaths(paths);
        Store = new AccountStore(fileSystem, Paths);
        Defaults = new HarnessDefaults(fileSystem, Paths);
        Providers = new ProviderClient(httpClientFactory);
        Usage = new UsageClient(httpClientFactory);
        Titles = new TitleClient(httpClientFactory);
        Materializer = new AccountMaterializer(Store, secrets, Paths, fileSystem);
    }

    public IFileSystem FileSystem { get; }

    public AccountPaths Paths { get; }

    public ISecretStore Secrets { get; }

    public AccountStore Store { get; }

    public HarnessDefaults Defaults { get; }

    public ProviderClient Providers { get; }

    /// <summary>Лимиты плана по ключу Z.ai (R0.8c); тот же http, свой кэш на 5 минут.</summary>
    public UsageClient Usage { get; }

    /// <summary>Фоновые микрозапросы модели: имя сессии и саммари переноса (R0.5c); тот же http.</summary>
    public TitleClient Titles { get; }

    public AccountMaterializer Materializer { get; }
}
