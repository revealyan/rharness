using System.Net;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Accounts;

/// <summary>Секреты в памяти: id → ключ; запоминает, что удаляли.</summary>
public sealed class FakeSecretStore : ISecretStore
{
    public Dictionary<string, string> Secrets { get; } = new(StringComparer.Ordinal);

    public List<string> Deleted { get; } = [];

    public string? Get(string accountId) => Secrets.GetValueOrDefault(accountId);

    public bool Exists(string accountId) => Secrets.ContainsKey(accountId);

    public void Set(string accountId, string secret) => Secrets[accountId] = secret;

    public void Delete(string accountId)
    {
        Secrets.Remove(accountId);
        Deleted.Add(accountId);
    }
}

/// <summary>Снимок запроса: метод, адрес, заголовки — сам HttpRequestMessage ProviderClient освобождает после отправки.</summary>
public sealed record CapturedRequest(string Method, string Uri, IReadOnlyDictionary<string, string> Headers);

/// <summary>Http-заглушка: запоминает снимки запросов, отвечает заданной функцией.</summary>
public sealed class CapturingHttpHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
{
    public List<CapturedRequest> Requests { get; } = [];

    public HttpClient CreateClient() => new(this, disposeHandler: false);

    /// <summary>JSON-ответ с кодом.</summary>
    public static CapturingHttpHandler Json(HttpStatusCode status, string body) => new(_ => Task.FromResult(new HttpResponseMessage(status)
    {
        Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
    }));

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var headers = request.Headers.ToDictionary(pair => pair.Key, pair => string.Join(",", pair.Value), StringComparer.OrdinalIgnoreCase);
        Requests.Add(new CapturedRequest(request.Method.Method, request.RequestUri!.ToString(), headers));
        return send(request);
    }
}

/// <summary>
/// Блок именованных аккаунтов (<see cref="KeyAccounts"/>) на фейках: каталог данных в памяти (<see cref="TestFileSystem"/>),
/// секреты — память, http — заглушка. Реальная сеть и DPAPI не используются.
/// </summary>
public sealed class KeyAccountsTestSetup
{
    public const string Root = @"C:\rharness-data-test";

    public const string Secret = "sk-test-secret-0123456789abcdef";

    public TestFileSystem FileSystem { get; } = new();

    public FakeSecretStore Secrets { get; } = new();

    public CapturingHttpHandler Http { get; }

    /// <summary>Окружение процесса — словарь (для native-ключа из env в accounts/models).</summary>
    public FakeEnvironmentProvider Environment { get; } = new();

    /// <summary>Блок целиком — как его собирает composition root.</summary>
    public KeyAccounts Block { get; }

    public AccountPaths Paths => Block.Paths;

    public AccountStore Store => Block.Store;

    public HarnessDefaults Defaults => Block.Defaults;

    public AccountMaterializer Materializer => Block.Materializer;

    public ProviderClient Providers => Block.Providers;

    /// <summary>Лимиты плана (R0.8c) — тот же http-заглушка, что и модели.</summary>
    public UsageClient Usage => Block.Usage;

    public KeyAccountsTestSetup(CapturingHttpHandler? http = null)
    {
        Http = http ?? CapturingHttpHandler.Json(HttpStatusCode.OK, """{"data":[]}""");
        Block = new KeyAccounts(FileSystem, new FakePathProvider(Root), Secrets, Http.CreateClient);
    }

    public string AccountsJson => FileSystem.Files.ContainsKey(Paths.AccountsFile) ? FileSystem.ReadAllText(Paths.AccountsFile) : string.Empty;

    /// <summary>Аккаунт-ключ с сохранённым секретом; id — из магазина. <paramref name="harness"/> — «claude» или «codex» (R0.11a).</summary>
    public AccountRecord AddKey(AccountProvider provider, string? baseUrl = null, string name = "Ключ", DateTime? createdAt = null, string harness = "claude")
    {
        var record = Store.Add(new AccountRecord(Store.NewId(), name, harness, AccountKind.ApiKey, createdAt ?? DateTime.UtcNow, provider, baseUrl));
        Secrets.Set(record.Id, Secret);
        return record;
    }

    public AccountRecord AddNative(string name = "Родной") =>
        Store.Add(new AccountRecord(Store.NewId(), name, "claude", AccountKind.Native, DateTime.UtcNow));
}
