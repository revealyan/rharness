using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Rharness.Protocol;
using Rharness.Supervisor.Env;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Tests.Accounts;
using Rharness.Supervisor.Tests.Env;
using Rharness.Supervisor.Tests.Harnesses;
using Rharness.Supervisor.Tests.Sessions;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// Привязка accounts/*, harnesses/*, env/detect на фейках: блок Harnesses — HarnessTestSetup (память, http и процессы —
/// заглушки), аккаунты — FakeAccountProvider, окружение — DetectorSetup; канал — LockedStringWriter, из него читаем
/// уведомления. Сессии — SessionsTestSetup (нужны реестру, ресурсам — нет). По умолчанию ничего не установлено
/// и аккаунтов нет — <see cref="InstallClaude"/> и <c>Provider.Accounts</c> задают состояние.
/// </summary>
internal sealed class ResourcesTestSetup
{
    public SessionsTestSetup Sessions { get; } = new();

    public HarnessTestSetup Harnesses { get; }

    public FakeAccountProvider Provider { get; } = new();

    /// <summary>Именованные аккаунты по ключу (R0.8a): магазин, секреты, база, http — фейки.</summary>
    public KeyAccountsTestSetup Keys { get; }

    public DetectorSetup Detector { get; }

    public AccountCache Cache { get; } = new();

    public LockedStringWriter Output { get; } = new();

    public OutboundCalls Outbound { get; }

    public AccountsMethods Accounts { get; }

    public HarnessesMethods HarnessMethods { get; }

    public ResourcesTestSetup(FakeHttpMessageHandler? http = null, DetectorSetup? detector = null, CapturingHttpHandler? keysHttp = null)
    {
        Harnesses = new HarnessTestSetup(http);
        Keys = new(keysHttp);
        Detector = detector ?? new DetectorSetup();
        Outbound = new OutboundCalls(new RpcWriter(Output));
        Accounts = new AccountsMethods(Provider, Harnesses.Catalog, Harnesses.Locator, Cache, Outbound, Keys.Block, Keys.Environment);
        HarnessMethods = new HarnessesMethods(Harnesses.Catalog, Harnesses.Installer, Harnesses.Locator, Outbound);
    }

    public HarnessDefinition Claude => Harnesses.Claude;

    /// <summary>OAuth-аккаунт, как его возвращает detect: источник — путь родного конфига.</summary>
    public static Rharness.Supervisor.Accounts.AccountInfo OAuthAccount { get; } = new(
        "claude:oauth", "claude", "Tester", Rharness.Supervisor.Accounts.AccountKind.Native, Rharness.Supervisor.Accounts.AccountSource.Config,
        Detail: @"C:\Users\tester\.claude\.credentials.json");

    /// <summary>Аккаунт-ключ, как его возвращает detect: источник — переменная, плюс маска секрета.</summary>
    public static Rharness.Supervisor.Accounts.AccountInfo ApiKeyAccount { get; } = new(
        "claude:apiKey", "claude", "Claude Code (ANTHROPIC_API_KEY)", Rharness.Supervisor.Accounts.AccountKind.Native, Rharness.Supervisor.Accounts.AccountSource.Env,
        Detail: "переменная окружения ANTHROPIC_API_KEY", SecretMask: "sk-…1234");

    /// <summary>Закреплённая версия Claude Code помечена установленной и текущей.</summary>
    public void InstallClaude() => Harnesses.InstallClaudeVersion(HarnessCatalog.ClaudeCodeVersion);

    public MethodRouter CreateRouter(Action<ClientInfo?>? onInitialized = null) =>
        SupervisorMethods.CreateRouter(Sessions.Manager, Accounts, HarnessMethods, Detector.Detector, onInitialized);

    /// <summary>Роутер после initialize — как в открытом канале.</summary>
    public async Task<MethodRouter> InitializedRouterAsync()
    {
        var router = CreateRouter();
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), TestContext.Current.CancellationToken);
        return router;
    }

    /// <summary>Кадры канала по порядку: уведомления и исходящие запросы (ответы оболочке идут через другой писатель).</summary>
    public List<RpcMessage> Frames() => RpcFraming.DecodeAll(Output.CompleteLines()).ToList();

    /// <summary>Уведомления метода в порядке поступления.</summary>
    public List<T> Notifications<T>(string method, JsonTypeInfo<T> typeInfo) where T : class =>
        Frames().Where(f => f.Method == method).Select(f => (T)f.Params!.Value.Deserialize(typeInfo)!).ToList();

    /// <summary>Ждёт условие (логин и установка идут в фоне): 5 с, иначе отмена.</summary>
    public async Task WaitUntilAsync(Func<bool> condition, CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }
}
