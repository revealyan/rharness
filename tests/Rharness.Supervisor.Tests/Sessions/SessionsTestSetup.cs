using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Tests.Host;
using Rharness.Supervisor.Tests.Accounts;
using Rharness.Supervisor.Tests.Harnesses;
using HarnessAccount = Rharness.Supervisor.Accounts.AccountInfo;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Провайдер аккаунтов на заготовках: detect — список из теста, materialize — словарь из теста.</summary>
internal sealed class FakeAccountProvider : IAccountProvider
{
    public string Harness => HarnessCatalog.ClaudeCodeName;

    public List<HarnessAccount> Accounts { get; } = [];

    public Dictionary<string, string?> Materialized { get; } = [];

    public List<HarnessAccount> MaterializedFor { get; } = [];

    public Task<IReadOnlyList<HarnessAccount>> DetectAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<HarnessAccount>>(Accounts);

    public Task<AccountValidation> ValidateAsync(HarnessAccount account, CancellationToken cancellationToken = default) =>
        Task.FromResult(new AccountValidation(account.Status, null, DateTimeOffset.UtcNow));

    public Task<LoginResult> LoginAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new LoginResult(Rharness.Supervisor.Accounts.LoginOutcome.Failed, null, null));

    public IReadOnlyDictionary<string, string?> Materialize(HarnessAccount account)
    {
        MaterializedFor.Add(account);
        return Materialized;
    }
}

/// <summary>
/// Блок Sessions на фейках: установленная изолированная версия Claude Code в памяти (через настоящий HarnessLocator),
/// аккаунт-заготовка, проект — каталог в памяти, адаптеры — фейки, канал — StringWriter. Таймауты короткие.
/// Настройки и фабрика адаптеров задаются конструктором — менеджер строится там же.
/// </summary>
internal sealed class SessionsTestSetup
{
    public const string Root = @"C:\rharness-test";

    public const string ProjectPath = @"C:\work\app";

    public const string OAuthAccountId = "claude:oauth";

    public static readonly string NodeExecutable = Path.Combine(Root, "runtime", "node", NodeRelease.Pinned.Version, "node.exe");

    public static readonly SessionManagerOptions TestOptions = new()
    {
        InitTimeout = TimeSpan.FromSeconds(2),
        ApprovalTimeoutMs = 300,
        MaxSessions = 2,
        SilentAfter = TimeSpan.FromMilliseconds(100),
    };

    public FakePathProvider Paths { get; } = new(Root);

    public TestFileSystem FileSystem { get; } = new();

    public FakeEnvironmentProvider Environment { get; } = new();

    public FakeAccountProvider Accounts { get; } = new();

    public StringWriter Output { get; } = new();

    public OutboundCalls Outbound { get; }

    public HarnessLocator Locator { get; }

    public SessionManagerOptions Options { get; }

    /// <summary>null — запуск изолированной установки; иначе — заданный exe.</summary>
    public HarnessLaunch? LaunchOverride { get; }

    /// <summary>Каждый созданный адаптер попадает сюда — тест ждёт его, чтобы подать init.</summary>
    public System.Threading.Channels.Channel<FakeHarnessAdapter> Created { get; } =
        System.Threading.Channels.Channel.CreateUnbounded<FakeHarnessAdapter>();

    public SessionManager Manager { get; }

    public SessionsTestSetup(SessionManagerOptions? options = null, Func<FakeHarnessAdapter>? adapterFactory = null, HarnessLaunch? launchOverride = null)
    {
        Options = options ?? TestOptions;
        LaunchOverride = launchOverride;
        var versions = new HarnessVersions(Paths, FileSystem);
        var runtime = new HarnessRuntime(Paths, FileSystem, () => throw new InvalidOperationException("сеть в тестах не нужна"));
        versions.MarkInstalled(HarnessCatalog.ClaudeCodeName, HarnessCatalog.ClaudeCodeVersion);
        versions.SetCurrent(HarnessCatalog.ClaudeCodeName, HarnessCatalog.ClaudeCodeVersion);
        Locator = new HarnessLocator(versions, runtime);

        FileSystem.CreateDirectory(ProjectPath);
        Accounts.Accounts.Add(new HarnessAccount(OAuthAccountId, "claude", "Tester", Rharness.Supervisor.Accounts.AccountKind.OAuth, Rharness.Supervisor.Accounts.AccountSource.Config));

        Outbound = new OutboundCalls(new RpcWriter(Output));
        Manager = new SessionManager(
            new HarnessCatalog(),
            harness => LaunchOverride ?? HarnessLaunch.Installed(Locator, harness),
            Accounts,
            FileSystem,
            new RunSpecBuilder(Environment),
            () =>
            {
                var adapter = adapterFactory?.Invoke() ?? new FakeHarnessAdapter();
                Created.Writer.TryWrite(adapter);
                return adapter;
            },
            Outbound,
            Options);
    }

    /// <summary>«Не установлен»: указатель current убран.</summary>
    public void UninstallClaude() =>
        FileSystem.DeleteFile(Path.Combine(Root, "harnesses", HarnessCatalog.ClaudeCodeName, HarnessVersions.CurrentFileName));

    public SessionStartParams StartParams(string? prompt = null, string? worktree = null, string? branch = null) =>
        new("claude", ProjectPath, OAuthAccountId, Prompt: prompt, Worktree: worktree, Branch: branch);

    /// <summary>Кадры канала по порядку: ответы, запросы, уведомления.</summary>
    public List<RpcMessage> Frames() => RpcFraming.DecodeAll(Output.ToString()).ToList();

    public List<SessionEvent> Events() =>
        Frames().Where(f => f.Method == Methods.SessionEvent)
            .Select(f => (SessionEvent)f.Params!.Value.Deserialize(ProtocolJson.Wire.SessionEvent)!)
            .ToList();

    /// <summary>Насос пишет в канал асинхронно — ждём, пока накопится <paramref name="count"/> событий сессии.</summary>
    public async Task<List<SessionEvent>> WaitForEventsAsync(int count, CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        while (Events().Count < count)
        {
            await Task.Delay(10, timeout.Token);
        }

        return Events();
    }

    /// <summary>Кадры, у которых есть id с method — исходящие запросы супервизора (approval/request).</summary>
    public List<RpcMessage> Requests() => Frames().Where(f => f.Id is not null && f.Method is not null).ToList();

    /// <summary>Ждёт условие (брокер и насос работают асинхронно): 5 с, иначе отмена.</summary>
    public async Task WaitUntilAsync(Func<bool> condition, CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    /// <summary>Событие апрува с заданным id и инструментом (input — фиксированный объект).</summary>
    public static ApprovalEvent Approval(string sessionId, string id, string tool, ApprovalStatus status, ApprovalDecision? decision = null, ApprovalReason? reason = null) =>
        new(sessionId, 0, default, id, tool, HostTest.Element("""{"command":"dotnet test"}"""), "Запустить команду: dotnet test", status, decision, reason);

    /// <summary>Старт с ожиданием адаптера и init: то, что делает настоящий харнес сразу после запуска.</summary>
    public async Task<(FakeHarnessAdapter Adapter, SessionStartResult Result)> StartAsync(string? prompt = null, CancellationToken ct = default)
    {
        var (adapter, start) = await StartPending(prompt, ct);
        adapter.Initialize();
        return (adapter, await start);
    }

    /// <summary>Старт запущен, адаптер создан, init ещё не подан.</summary>
    public async Task<(FakeHarnessAdapter Adapter, Task<SessionStartResult> Start)> StartPending(string? prompt = null, CancellationToken ct = default)
    {
        var start = Manager.StartAsync(StartParams(prompt), ct);
        return (await Created.Reader.ReadAsync(ct), start);
    }
}
