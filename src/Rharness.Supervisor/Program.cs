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

// Хост супервизора (АДР-002): child — канал stdio; standalone (R0.5b) — именованный пайп, сессии переживают закрытие окна.
// Одна JSON-строка (UTF-8, \n) на сообщение (АДР-003); читаем и пишем сырые потоки, чтобы не зависеть от кодовой страницы
// консоли Windows; stderr — только лог. Composition root без DI-контейнера: настоящие реализации блоков, один писатель
// канала, исходящие вызовы, роутер с реестром методов, хост. Выход — код 0: конец stdin (child) или supervisor/shutdown
// (оба режима; R0.8c), в standalone ещё таймаут простоя; -32001 → код 3 (child; в standalone закрывается только клиент).
// Пайп занят другим процессом — «уже работает», код 0.
var arguments = SupervisorArguments.Parse(args);
var mode = arguments.Standalone ? SupervisorMode.Standalone : SupervisorMode.Child;
var startedAt = DateTime.UtcNow;

// stderr — только лог; UTF-8, чтобы кириллица в логе не зависела от кодовой страницы консоли. Дублируется в кольцевой
// буфер последних 2000 строк — supervisor/logs/tail (R0.8c); в канал лог не попадает.
using var stderr = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
{
    AutoFlush = true,
    NewLine = "\n",
};
var log = new RingTextWriter(stderr, RingTextWriter.DefaultCapacity);

// standalone: пару пайпов (.in/.out) занимаем до всего остального — второй экземпляр с тем же именем видит занятые имена
// и выходит с кодом 0, не тронув базу (MarkAllExited ниже пометил бы живые сессии первого экземпляра умершими)
NamedPipeServer.Pipes? claimed = null;
if (mode == SupervisorMode.Standalone)
{
    try
    {
        claimed = NamedPipeServer.Listen(arguments.EffectivePipeName);
    }
    catch (Exception e) when (NamedPipeServer.IsAlreadyRunning(e))
    {
        log.WriteLine($"rharness-supervisor: пайпы {arguments.EffectivePipeName}{SupervisorPipeName.InboundSuffix}/{SupervisorPipeName.OutboundSuffix} заняты — уже работает; выходим с кодом 0");
        return RpcHost.ExitCodeEof;
    }
}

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
// и approval/request, что оболочка. Без включённого remote ответвление ничего не стоит: ни сокетов, ни таймеров.
var remoteHub = new RemoteHub();
// Канал: child — stdout через RemoteTap (цель писателя фиксирована); standalone — переключаемый писатель, NamedPipeServer направляет
// его в поток .out текущего клиента (R0.5b), ответвление в RemoteHub — колбэком писателя. Единственный писатель — ответы и исходящие
// вызовы не перемешиваются.
using var stdout = mode == SupervisorMode.Child
    ? new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true, NewLine = "\n" }
    : null; // standalone — stdout не нужен, using по null ничего не делает
var output = new SwitchableTextWriter(log, tap: remoteHub.Tap); // standalone: цель — поток текущего клиента
var writer = mode == SupervisorMode.Child ? new RpcWriter(new RemoteTap(stdout!, remoteHub)) : new RpcWriter(output);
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
    projects: store, // проекты сайдбара (R0.3) — та же база, отдельным интерфейсом IProjectStore
    titler: new SessionTitler(keyAccounts, accountProvider, environment)); // имя от модели и саммари переноса (R0.5c) — микрозапросы к провайдеру аккаунта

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
    mode, Environment.ProcessId, startedAt, paths.Root, store.DatabaseFile,
    () => SupervisorLifecycle.LiveSessions(sessions), log, shutdown);
var services = new SupervisorServices(lifecycle, new StorageAdmin(store, paths.Root, fileSystem));

// Remote control: блоку нужен общий роутер (удалённые запросы идут в него же через ограниченный RemoteRouter), а роутеру нужен блок
// для регистрации remote/*. В standalone роутер новый на каждого клиента — берём последний собранный (BuildRouter ниже).
MethodRouter? currentRouter = null;
var remote = new RemoteControl(() => currentRouter ?? throw new InvalidOperationException("роутер супервизора ещё не собран"), remoteHub, outbound, log);
// foreign/* — чужие сессии Claude Code в родном ~/.claude/projects (только чтение), импорт в нашу базу (R0.3b)
var foreign = new ForeignSessions(ClaudeNativeSessions.FromEnvironment(environment), catalog, store);

// Роутер: child — один на процесс; standalone — новый на каждого клиента (рукопожатие у каждого своё), фабрика — у NamedPipeServer
MethodRouter BuildRouter()
{
    var router = SupervisorMethods.CreateRouter(sessions, accounts, harnesses, detector,
        client => log.WriteLine($"rharness-supervisor: initialize от {client?.Name ?? "?"} {client?.Version ?? "?"}"), files, git, services, mcp.Methods, skills.Methods,
        remote: remote);
    router.RegisterForeign(foreign);
    currentRouter = router;
    return router;
}

// фоновый опрос лимитов: каждые 10 минут для аккаунтов с живой сессией, о которых спрашивали accounts/usage → accounts/usageChanged
var usage = new UsageMonitor(accounts, () => sessions.List().Where(s => s.State != SessionState.Exited).Select(s => s.AccountId), outbound);
usage.Start();

int code;
if (mode == SupervisorMode.Standalone)
{
    var server = new NamedPipeServer(claimed!, BuildRouter, writer, outbound, output, shutdown,
        () => SupervisorLifecycle.LiveSessions(sessions), arguments.IdleTimeout, log);
    code = await server.RunAsync();
}
else
{
    using var stdin = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    var host = new RpcHost(stdin, writer, BuildRouter(), outbound, log, shutdown);
    code = await host.RunAsync();
}

await remote.DisposeAsync(); // закрыть слушатель и подключения телефонов
await usage.DisposeAsync();
await files.DisposeAsync(); // наблюдатели файлов — снять
await sessions.DisposeAsync();
await accounts.DisposeAsync();
store.Dispose();
mcp.Dispose();
return code;
