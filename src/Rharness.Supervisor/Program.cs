using System.Text;
using Rharness.Adapters;
using Rharness.Adapters.Claude;
using Rharness.Adapters.Codex;
using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Env;
using Rharness.Supervisor.Files;
using Rharness.Supervisor.Git;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Mcp;
using Rharness.Supervisor.Remote;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Skills;
using Rharness.Supervisor.Storage;

// Хост child (АДР-002): канал — stdio; одна JSON-строка (UTF-8, \n) на сообщение (АДР-003).
// Читаем и пишем сырые потоки, чтобы не зависеть от кодовой страницы консоли Windows; stderr — только лог.
// Composition root без DI-контейнера: настоящие реализации блоков, один писатель канала, исходящие вызовы,
// роутер с реестром методов, хост. Конец stdin → убить все сессии (SessionManager.DisposeAsync) → код 0; -32001 → код 3;
// supervisor/shutdown (R0.8c) → тот же код 0 по сигналу изнутри.
var arguments = SupervisorArguments.Parse(args);
var startedAt = DateTime.UtcNow;

using var stdin = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
using var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
{
    AutoFlush = true,
    NewLine = "\n",
};

// stderr — только лог; UTF-8, чтобы кириллица в логе не зависела от кодовой страницы консоли. Дублируется в кольцевой
// буфер последних 2000 строк — supervisor/logs/tail (R0.8c); в канал лог не попадает.
using var stderr = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
{
    AutoFlush = true,
    NewLine = "\n",
};
var log = new RingTextWriter(stderr, RingTextWriter.DefaultCapacity);

// Harnesses: каталог, версии, приватный Node, установщик, локатор — настоящая файловая система и процессы
var environment = new SystemEnvironmentProvider();
// --root > RHARNESS_DATA_DIR (изолированный запуск оболочки живыми проверками, чтобы не трогать базу владельца) > %LOCALAPPDATA%
var dataDirOverride = arguments.Root ?? Environment.GetEnvironmentVariable("RHARNESS_DATA_DIR");
IPathProvider paths = dataDirOverride is { Length: > 0 } root ? new FixedPathProvider(root) : new LocalAppDataPathProvider(environment);
var fileSystem = new SystemFileSystem();
var runner = new SystemProcessRunner();
Func<HttpClient> http = () => new HttpClient();
var versions = new HarnessVersions(paths, fileSystem);
var runtime = new HarnessRuntime(paths, fileSystem, http);
var locator = new HarnessLocator(versions, runtime);
var installer = new HarnessInstaller(fileSystem, runner, versions, runtime);
var catalog = new HarnessCatalog();

// Accounts и Environment: родной конфиг Claude, окно входа — новый терминал, локатор установленного харнеса;
// именованные аккаунты по ключу (R0.8a): метаданные accounts.json, секреты — DPAPI-файлы, база defaults.json в каталоге данных
var accountProvider = new ClaudeAccountProvider(
    fileSystem, environment, runner, http, new TerminalLoginWindow(), () => locator.Locate(HarnessCatalog.ClaudeCode));
ISecretStore secrets = OperatingSystem.IsWindows()
    ? new DpapiSecretStore(fileSystem, new AccountPaths(paths).SecretsDirectory)
    : throw new PlatformNotSupportedException("Секреты аккаунтов: для этой ОС нужна реализация ISecretStore (Windows — DPAPI, macOS — Keychain).");
var keyAccounts = new KeyAccounts(fileSystem, paths, secrets, http);
var detector = new EnvironmentDetector(environment, fileSystem, runner);

// Sessions: адаптер по харнесу каталога (АДР-001: свой адаптер на нативный харнес) — Claude на stream-json, Codex на app-server
// (R0.11a, АДР-007); оба на настоящих процессах. Без --harness-exe — изолированная установка (АДР-005),
// с ним — запуск заданного exe напрямую (живая проба на машине, где харнес стоит в PATH, а не у нас).
// Хранилище транскриптов — SQLite в каталоге данных (АДР-006); при старте всё, что прошлое состояние процесса
// оставило «живым», помечаем умершим (7.4: сессии умирают вместе с супервизором, продолжение — resume из базы)
var store = SqliteSessionStore.Open(paths);
store.MarkAllExited();

// Реестры MCP-серверов и навыков (R0.8b): свой реестр серверов — в общей базе, секреты — общее хранилище; сессии подаются
// --mcp-config (конфиг из включённых серверов) и --add-dir (каталог навыков) — только когда есть включённое (флаги Claude Code)
var mcp = new McpBlock(fileSystem, paths, secrets, http);
var skills = new SkillsBlock(fileSystem, paths, http);
static string[] Materialization(string harness, string? path, string flag) =>
    harness == HarnessCatalog.ClaudeCodeName && path is not null ? [flag, path] : [];
// Remote control (R0.10a): исходящий канал ответвляется в RemoteHub — телефон получает те же session/event, tasksChanged
// и approval/request, что оболочка. Без включённого remote ответвление ничего не стоит: ни сокетов, ни циклов.
var remoteHub = new RemoteHub();
var writer = new RpcWriter(new RemoteTap(stdout, remoteHub));
var outbound = new OutboundCalls(writer);
var harnessExe = arguments.HarnessExe;
var sessions = new SessionManager(
    catalog,
    harness => harnessExe is { } exe ? new HarnessLaunch(exe, []) : HarnessLaunch.Installed(locator, harness),
    accountProvider,
    fileSystem,
    new RunSpecBuilder(environment, harness => [.. Materialization(harness, mcp.ConfigPathIfEnabled(), "--mcp-config"), .. Materialization(harness, skills.AddDirPathIfEnabled(), "--add-dir")]),
    harness => harness.Name == HarnessCatalog.CodexName
        ? new CodexAdapter(new SystemProcessLauncher(), SupervisorInfo.Version)
        : new ClaudeAdapter(new SystemProcessLauncher()),
    outbound,
    store,
    keyAccounts: keyAccounts,
    projects: store); // проекты сайдбара (R0.3) — та же база, отдельным интерфейсом IProjectStore

// Привязка accounts/*, harnesses/*, env/detect: те же экземпляры блоков, кэш статусов — в памяти
var accountCache = new AccountCache();
var accounts = new AccountsMethods(accountProvider, catalog, locator, accountCache, outbound, keyAccounts, environment);
var harnesses = new HarnessesMethods(catalog, installer, locator, outbound);

// Files и Git (R0.7): git ищется в PATH на каждый вызов тем же локатором, что и в детекторе окружения, запускается через
// IProcessLauncher адаптера (Job Object, kill-tree); слежение за файлами шлёт files/changed через общий писатель канала
var gitLocator = new PathToolLocator(environment, fileSystem);
var gitRunner = new GitRunner(() => gitLocator.Find("git"), new SystemProcessLauncher());
var files = new FilesMethods(
    new FileTree(gitRunner),
    new FileWatchers(outbound.NotifyFilesChangedAsync, onError: e => log.WriteLine($"rharness-supervisor: files/changed не отправлено: {e.Message}")));
var git = new GitMethods(gitRunner);

// R0.8c: жизненный цикл (status/shutdown/restart/logs), администратор хранилища (storage/*), лимиты аккаунтов (accounts/usage)
var shutdown = new ShutdownSignal();
var lifecycle = new SupervisorLifecycle(
    SupervisorMode.Child, Environment.ProcessId, startedAt, paths.Root, store.DatabaseFile,
    () => SupervisorLifecycle.LiveSessions(sessions), log, shutdown);
var services = new SupervisorServices(lifecycle, new StorageAdmin(store, paths.Root, fileSystem));

// Remote control: блоку нужен общий роутер (удалённые запросы идут в него же через ограниченный RemoteRouter) — берёт лениво,
// роутеру нужен блок для регистрации remote/*; замыкаем через accessor, а не через null!
MethodRouter? router = null;
var remote = new RemoteControl(() => router ?? throw new InvalidOperationException("роутер супервизора ещё не собран"), remoteHub, outbound, log);
router = SupervisorMethods.CreateRouter(sessions, accounts, harnesses, detector, client =>
    log.WriteLine($"rharness-supervisor: initialize от {client?.Name ?? "?"} {client?.Version ?? "?"}"), files, git, services, mcp.Methods, skills.Methods, remote: remote);

// foreign/* — чужие сессии Claude Code в родном ~/.claude/projects (только чтение), импорт в нашу базу (R0.3b)
var foreign = new ForeignSessions(ClaudeNativeSessions.FromEnvironment(environment), catalog, store);
router.RegisterForeign(foreign);

// фоновый опрос лимитов: каждые 10 минут для аккаунтов с живой сессией, о которых спрашивали accounts/usage → accounts/usageChanged
var usage = new UsageMonitor(accounts, () => sessions.List().Where(s => s.State != SessionState.Exited).Select(s => s.AccountId), outbound);
usage.Start();

var host = new RpcHost(stdin, writer, router, outbound, log, shutdown);
var code = await host.RunAsync();
await remote.DisposeAsync(); // закрыть слушатель и подключения телефонов
await usage.DisposeAsync();
await files.DisposeAsync(); // наблюдатели файлов — снять
await sessions.DisposeAsync();
await accounts.DisposeAsync();
store.Dispose();
mcp.Dispose();
return code;
