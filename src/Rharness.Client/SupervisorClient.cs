using System.Text.Json;
using System.Text.Json.Nodes;
using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Фасад «всё, что нужно оболочке, чтобы говорить с супервизором» (задача 9): подключение (spawn + <c>initialize</c>),
/// типизированные методы по ресурсам (<see cref="Accounts"/>, <see cref="Harnesses"/>, <see cref="Env"/>, <see cref="Sessions"/>,
/// <see cref="Approval"/>, <see cref="Files"/>, <see cref="Git"/>, <see cref="Lifecycle"/>, <see cref="Storage"/>, <see cref="Tasks"/>, <see cref="Processes"/>, <see cref="Mcp"/>, <see cref="Skills"/>), события канала — типизированные API.
/// (файл SupervisorClient.Events.cs). Транспорт подменяется: конструктор с <see cref="IDuplexTransport"/> (в тестах —
/// <see cref="InMemoryTransport"/>), реальный потомок — <see cref="Spawn"/>, отдельный процесс — <see cref="AttachAsync"/>
/// (режим — <see cref="Mode"/>). Пока супервизор на часть методов отвечает NOT_SUPPORTED — клиент просто пробрасывает <see cref="RpcException"/>.
/// </summary>
public sealed partial class SupervisorClient : IAsyncDisposable
{
    /// <summary><c>clientInfo</c> по умолчанию — имя и версия оболочки, только для лога супервизора.</summary>
    public static readonly ClientInfo DefaultClientInfo = new("rharness", "0.1.0");

    private readonly RpcConnection _connection;
    private int _disposed;

    /// <param name="transport">Канал (уже запущенный потомок, пара пайпов standalone или фейк).</param>
    /// <param name="clientInfo">Имя и версия оболочки для <c>initialize</c>.</param>
    /// <param name="defaultTimeout">Ожидание ответов по умолчанию — <see cref="RpcTimeouts.Default"/>.</param>
    /// <param name="mode">Режим супервизора; null — по транспорту (<see cref="NamedPipeTransport"/> → standalone, иначе child).</param>
    public SupervisorClient(IDuplexTransport transport, ClientInfo? clientInfo = null, TimeSpan? defaultTimeout = null, SupervisorMode? mode = null)
    {
        _connection = new RpcConnection(transport, defaultTimeout);
        Mode = mode ?? (transport is NamedPipeTransport ? SupervisorMode.Standalone : SupervisorMode.Child);
        ClientInfo = clientInfo ?? DefaultClientInfo;
        Accounts = new AccountsApi(_connection);
        Harnesses = new HarnessesApi(_connection);
        Env = new EnvApi(_connection);
        Sessions = new SessionsApi(_connection);
        Approval = new ApprovalApi(_connection);
        Defaults = new DefaultsApi(_connection);
        Files = new FilesApi(_connection);
        Git = new GitApi(_connection);
        Lifecycle = new SupervisorApi(_connection);
        Storage = new StorageApi(_connection);
        Tasks = new TasksApi(_connection);
        Processes = new ProcessesApi(_connection);
        Mcp = new McpApi(_connection);
        Skills = new SkillsApi(_connection);
        Projects = new ProjectsApi(_connection);
        Remote = new RemoteApi(_connection);
    }

    /// <summary>Имя и версия оболочки — ушли в <c>initialize</c>.</summary>
    public ClientInfo ClientInfo { get; }

    /// <summary>Ответ <c>initialize</c>: версия супервизора, capabilities уровня протокола. null, пока не подключены.</summary>
    public InitializeResult? Supervisor { get; private set; }

    /// <summary>
    /// Как запущен супервизор (АДР-002): <c>standalone</c> — отдельный процесс, мы подключены по паре пайпов (его закрытие
    /// не убивает сессии, разрыв канала — «соединение потеряно», а не «супервизор вышел»); <c>child</c> — наш потомок по stdio.
    /// </summary>
    public SupervisorMode Mode { get; }

    /// <summary>Сырой канал — для методов вне фасада и диагностики (таймауты, Closed).</summary>
    public RpcConnection Connection => _connection;

    /// <summary>Супервизор вышел: код выхода, хвост stderr. Завершается и при <see cref="DisposeAsync"/>.</summary>
    public Task<TransportClosed> Closed => _connection.Closed;

    /// <summary><c>accounts/*</c>.</summary>
    public AccountsApi Accounts { get; }

    /// <summary><c>harnesses/*</c>.</summary>
    public HarnessesApi Harnesses { get; }

    /// <summary><c>env/*</c>.</summary>
    public EnvApi Env { get; }

    /// <summary><c>session/*</c>.</summary>
    public SessionsApi Sessions { get; }

    /// <summary><c>approval/respond</c>.</summary>
    public ApprovalApi Approval { get; }

    /// <summary><c>defaults/*</c> — база харнеса (R0.8a).</summary>
    public DefaultsApi Defaults { get; }

    /// <summary><c>files/*</c> — дерево, чтение, картинки, слежение (R0.7).</summary>
    public FilesApi Files { get; }

    /// <summary><c>git/*</c> — статус, дифф, история, ветки (R0.7).</summary>
    public GitApi Git { get; }
    /// <summary><c>session/tasks</c> — задачи стикера (R0.6).</summary>
    public TasksApi Tasks { get; }

    /// <summary><c>process/*</c>, <c>ports/list</c> — процессы и порты сессий (R0.6).</summary>
    public ProcessesApi Processes { get; }

    /// <summary><c>supervisor/*</c> — статус, выход, хвост лога (R0.8c; capability <c>supervisor.lifecycle</c>); перезапуск в child-режиме делает сама оболочка. Сам ответ <c>initialize</c> — <see cref="Supervisor"/>.</summary>
    public SupervisorApi Lifecycle { get; }

    /// <summary><c>storage/*</c> — архив и хранение (R0.8c).</summary>
    public StorageApi Storage { get; }

    /// <summary><c>mcp/*</c> — публичный реестр MCP и свои серверы (R0.8b).</summary>
    public McpApi Mcp { get; }

    /// <summary><c>skills/*</c> — индекс навыков и установленные (R0.8b).</summary>
    public SkillsApi Skills { get; }
    /// <summary><c>project/*</c> — проекты сайдбара (R0.3).</summary>
    public ProjectsApi Projects { get; }

    /// <summary><c>remote/*</c> — Remote control: включить, статус (url и токен для QR), выключить, отозвать (R0.10a; capability <c>remote.control</c>).</summary>
    public RemoteApi Remote { get; }

    /// <summary>Спавнит rharness-supervisor как потомка (режим child, АДР-002) там, где его нашёл локатор.</summary>
    /// <exception cref="SupervisorNotFoundException">Ни настройка, ни папка оболочки не дали exe.</exception>
    public static SupervisorClient Spawn(
        ISupervisorLocator? locator = null,
        ClientInfo? clientInfo = null,
        TimeSpan? defaultTimeout = null,
        IReadOnlyList<string>? arguments = null)
    {
        locator ??= new SupervisorLocator();
        var exe = locator.Locate() ?? throw new SupervisorNotFoundException(locator.Candidates());
        return new SupervisorClient(new StdioChildTransport(exe, arguments), clientInfo, defaultTimeout);
    }

    /// <summary>
    /// Подключиться к уже работающему standalone-супервизору (режим standalone, АДР-002, R0.5b) по паре пайпов адреса
    /// <paramref name="pipeName"/> и сделать handshake. Пайпов нет или они заняты дольше <paramref name="connectTimeout"/> —
    /// <see cref="TimeoutException"/>; версия не совпала — <see cref="ProtocolVersionMismatchException"/>. При любой неудаче
    /// канал закрывается. Кто запускает супервизор — не здесь (это <c>StandaloneOrChildSupervisorFactory</c> оболочки).
    /// </summary>
    public static async Task<SupervisorClient> AttachAsync(string? pipeName = null, ClientInfo? clientInfo = null, TimeSpan? defaultTimeout = null,
        TimeSpan? connectTimeout = null, CancellationToken ct = default)
    {
        var transport = await NamedPipeTransport.ConnectAsync(SupervisorPipeName.Resolve(pipeName), connectTimeout, ct).ConfigureAwait(false);
        var client = new SupervisorClient(transport, clientInfo, defaultTimeout);
        try
        {
            await client.ConnectAsync(ct).ConfigureAwait(false);
            return client;
        }
        catch
        {
            await client.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Запускает канал и делает handshake: <c>initialize</c> с <see cref="ProtocolInfo.Version"/>. Несовпадение версии →
    /// <see cref="ProtocolVersionMismatchException"/> (супервизор после ответа закрывает канал). При любой неудаче канал закрывается.
    /// </summary>
    public async Task<InitializeResult> ConnectAsync(CancellationToken ct = default)
    {
        _connection.Start();
        try
        {
            var parms = new InitializeParams(ProtocolInfo.Version, ClientInfo).ToJson();
            var hello = await _connection.CallAsync<InitializeResult>(Methods.Initialize, parms, ct).ConfigureAwait(false);
            if (hello.ProtocolVersion != ProtocolInfo.Version)
            {
                // супервизор ответил успехом с другой версией — по протоколу так не бывает, но оболочка защищается
                var data = new JsonObject { ["supported"] = new JsonArray(hello.ProtocolVersion) };
                var error = new RpcError((int)RpcErrorCode.ProtocolVersionMismatch, "Protocol version mismatch",
                    JsonSerializer.SerializeToElement(data, ProtocolJson.Wire.JsonObject));
                throw new ProtocolVersionMismatchException(error);
            }

            return Supervisor = hello;
        }
        catch
        {
            await DisposeAsync().ConfigureAwait(false); // не оставлять потомка висеть
            throw;
        }
    }

    /// <summary>События одной сессии (фильтр общего <see cref="SessionEventReceived"/> по <c>sessionId</c>); Dispose — отписка.</summary>
    public IDisposable SubscribeSessionEvents(string sessionId, Action<SessionEvent> handler)
    {
        Action<SessionEvent> filter = e =>
        {
            if (e.SessionId == sessionId)
            {
                handler(e);
            }
        };

        SessionEventReceived += filter;
        return new Subscription(() => SessionEventReceived -= filter);
    }

    /// <summary>Закрывает канал: child — stdin потомка → EOF (супервизор убивает сессии, выходит с кодом 0), иначе kill-tree; standalone — только отключаемся, супервизор и сессии живут.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _connection.DisposeAsync().ConfigureAwait(false);
    }

    private sealed class Subscription(Action release) : IDisposable
    {
        public void Dispose() => release();
    }
}
