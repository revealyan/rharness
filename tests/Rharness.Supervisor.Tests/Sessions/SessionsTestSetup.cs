using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Storage;
using Rharness.Supervisor.Tests.Host;
using Rharness.Supervisor.Tests.Accounts;
using Rharness.Supervisor.Tests.Harnesses;
using HarnessAccount = Rharness.Supervisor.Accounts.AccountInfo;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Блок Sessions на фейках: изолированная версия Claude Code в памяти (настоящий HarnessLocator), аккаунт-заготовка,
/// проект — каталог в памяти, адаптеры — фейки, канал — LockedStringWriter; таймауты короткие; настройки и фабрика — конструктором.</summary>
internal sealed partial class SessionsTestSetup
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

    public LockedStringWriter Output { get; } = new();

    public OutboundCalls Outbound { get; }

    public HarnessLocator Locator { get; }

    public SessionManagerOptions Options { get; }

    /// <summary>null — запуск изолированной установки; иначе — заданный exe.</summary>
    public HarnessLaunch? LaunchOverride { get; }

    /// <summary>Именованные аккаунты по ключу и база харнеса (R0.8a); null — блок не подключён.</summary>
    public KeyAccountsTestSetup? Keys { get; }

    /// <summary>Каждый созданный адаптер попадает сюда — тест ждёт его, чтобы подать init.</summary>
    public System.Threading.Channels.Channel<FakeHarnessAdapter> Created { get; } =
        System.Threading.Channels.Channel.CreateUnbounded<FakeHarnessAdapter>();

    /// <summary>Хранилище: по умолчанию выключено (<see cref="NullSessionStore"/>), тестам истории нужен настоящий SQLite — <see cref="WithStore"/>.</summary>
    public ISessionStore Store { get; }

    /// <summary>Проекты сайдбара (R0.3): по умолчанию выключены; тестам проектов нужна та же SQLite-база, что <see cref="Store"/>.</summary>
    public IProjectStore Projects { get; }

    public SessionManager Manager { get; }

    /// <param name="store">Настоящее хранилище для тестов R0.5; null — без истории.</param>
    /// <param name="keys">Именованные аккаунты по ключу и база харнеса (R0.8a); null — блок не подключён.</param>
    /// <param name="projects">Проекты (R0.3); null — без проектов.</param>
    /// <param name="decorateChannel">Обернуть «stdout» канала (R0.10a: RemoteTap поверх <see cref="Output"/>); null — как есть.</param>
    /// <param name="titler">Фоновые микрозапросы модели (R0.5c); null — выключены, имя остаётся из промпта.</param>
    public SessionsTestSetup(
        SessionManagerOptions? options = null,
        Func<FakeHarnessAdapter>? adapterFactory = null,
        HarnessLaunch? launchOverride = null,
        ISessionStore? store = null,
        KeyAccountsTestSetup? keys = null,
        IProjectStore? projects = null,
        Func<TextWriter, TextWriter>? decorateChannel = null,
        ISessionTitler? titler = null)
    {
        Options = options ?? TestOptions;
        LaunchOverride = launchOverride;
        Store = store ?? NullSessionStore.None;
        Keys = keys;
        Projects = projects ?? NullProjectStore.None;
        var versions = new HarnessVersions(Paths, FileSystem);
        var runtime = new HarnessRuntime(Paths, FileSystem, () => throw new InvalidOperationException("сеть в тестах не нужна"));
        versions.MarkInstalled(HarnessCatalog.ClaudeCodeName, HarnessCatalog.ClaudeCodeVersion);
        versions.SetCurrent(HarnessCatalog.ClaudeCodeName, HarnessCatalog.ClaudeCodeVersion);
        Locator = new HarnessLocator(versions, runtime);

        FileSystem.CreateDirectory(ProjectPath);
        Accounts.Accounts.Add(new HarnessAccount(OAuthAccountId, "claude", "Tester", Rharness.Supervisor.Accounts.AccountKind.Native, Rharness.Supervisor.Accounts.AccountSource.Config));

        Outbound = new OutboundCalls(new RpcWriter(decorateChannel?.Invoke(Output) ?? Output));
        Manager = new SessionManager(
            new HarnessCatalog(),
            harness => LaunchOverride ?? HarnessLaunch.Installed(Locator, harness),
            Accounts,
            FileSystem,
            new RunSpecBuilder(Environment),
            _ =>
            {
                var adapter = adapterFactory?.Invoke() ?? new FakeHarnessAdapter();
                Created.Writer.TryWrite(adapter);
                return adapter;
            },
            Outbound,
            Store,
            Options,
            keys?.Block,
            Projects,
            titler);
    }

    /// <summary>«Не установлен»: указатель current убран.</summary>
    public void UninstallClaude() =>
        FileSystem.DeleteFile(Path.Combine(Root, "harnesses", HarnessCatalog.ClaudeCodeName, HarnessVersions.CurrentFileName));

    /// <summary>R0.11a: Codex закреплённой версии помечен установленным и текущим (по умолчанию в схеме стоит только Claude).</summary>
    public void InstallCodex(string version = HarnessCatalog.CodexVersion)
    {
        var versions = new HarnessVersions(Paths, FileSystem);
        versions.MarkInstalled(HarnessCatalog.CodexName, version);
        versions.SetCurrent(HarnessCatalog.CodexName, version);
    }

    /// <summary>Аккаунт-ключ Codex в подключённом блоке именованных аккаунтов (тесты R0.11a зовут с <c>keys</c>).</summary>
    public SessionStartParams CodexStartParams(string accountId, string? prompt = null, string? model = null) =>
        new(HarnessCatalog.CodexName, ProjectPath, accountId, Prompt: prompt, Model: model);

    public SessionStartParams StartParams(string? prompt = null, string? worktree = null, string? branch = null) =>
        new("claude", ProjectPath, OAuthAccountId, Prompt: prompt, Worktree: worktree, Branch: branch);

    /// <summary>Кадры канала по порядку: ответы, запросы, уведомления.</summary>
    public List<RpcMessage> Frames() => RpcFraming.DecodeAll(Output.CompleteLines()).ToList();

    public List<SessionEvent> Events() =>
        Frames().Where(f => f.Method == Methods.SessionEvent)
            .Select(f => (SessionEvent)f.Params!.Value.Deserialize(ProtocolJson.Wire.SessionEvent)!)
            .ToList();
}
