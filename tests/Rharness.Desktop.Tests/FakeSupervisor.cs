using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>
/// Фиктивный супервизор на строках (по образцу Presentation.Tests): читает кадры клиента из <see cref="InMemoryTransport"/>,
/// отвечает по реестру (метод → готовый результат), метод без обработчика — -32601. По умолчанию: handshake, ping (барьер),
/// пустые списки — «ничего не настроено»; тесты перекрывают обработчики своими. Всё пришедшее — в <see cref="Requests"/>.
/// </summary>
public sealed class FakeSupervisor : IAsyncDisposable
{
    public const string ClaudeCatalog =
        """{"harnesses":[{"name":"claude","title":"Claude Code","version":"2.1.354","sizeBytes":123456}]}""";

    public const string ClaudeNotInstalled =
        """{"harnesses":[{"name":"claude","state":"notInstalled","capabilities":[]}]}""";

    public const string ClaudeInstalled =
        """{"harnesses":[{"name":"claude","state":"installed","installedVersion":"2.1.354","path":"C:\\h\\claude.cmd","capabilities":["thinking"]}]}""";

    public const string ClaudeAccount =
        """{"accounts":[{"id":"claude:oauth","harness":"claude","name":"Claude Code (OAuth)","kind":"native","source":"config","status":"valid","detail":"C:\\Users\\me\\.claude\\.credentials.json"}]}""";

    /// <summary>Результат harnesses/install — статус харнеса под ключом harness.</summary>
    public const string ClaudeInstallResult =
        """{"harness":{"name":"claude","state":"installed","installedVersion":"2.1.354","path":"C:\\h\\claude.cmd","capabilities":["thinking"]}}""";

    public const string Tools =
        """{"tools":[{"name":"git","found":true,"version":"2.53","path":"C:\\git\\git.exe","purpose":"для диффов и worktree"},{"name":"uv","found":false,"purpose":"python","installHint":"winget install uv"}]}""";

    /// <summary>Ответ initialize — как у настоящего супервизора; тест, удерживающий handshake, отвечает им сам.</summary>
    public const string Handshake =
        """{"protocolVersion":"1","supervisorVersion":"0.1.0","encoding":"json","capabilities":["harnesses.install","accounts.login","env.detect","approval.interactive"]}""";

    /// <summary>Handshake с R0.8: аккаунты по ключу, база, lifecycle, хранение, лимиты (кнопка «Добавить аккаунт», блок хранения).</summary>
    public const string HandshakeR08 =
        """{"protocolVersion":"1","supervisorVersion":"0.3.1","encoding":"json","capabilities":["harnesses.install","accounts.login","env.detect","approval.interactive","accounts.apiKey","defaults","supervisor.lifecycle","storage.admin","accounts.usage"]}""";

    public const string SupervisorStatus =
        """{"mode":"child","pid":4242,"version":"0.3.1","startedAt":"2026-12-26T10:00:00.000Z","uptimeMs":3725000,"dataDir":"C:\\tmp\\rh","dbPath":"C:\\tmp\\rh\\rharness.db","sessionsLive":1,"logPath":null}""";

    public const string SupervisorLog =
        """{"lines":["[10:00:00] supervisor started","[10:00:01] claude 2.1.354 ready","[10:00:02] session s_1 started (project C:\\proj)"]}""";

    public const string StorageStats =
        """{"dbPath":"C:\\tmp\\rh\\rharness.db","dbSizeBytes":524288,"sessions":{"live":1,"closed":3,"exited":2},"events":1200,"oldestEventAt":"2026-12-20T08:00:00.000Z"}""";

    public const string McpRegistryContext7 =
        """{"entries":[{"id":"io.github.upstash/context7","name":"Context7","description":"Up-to-date code docs for any prompt","repository":{"url":"https://github.com/upstash/context7","source":"github"},"version":"1.0.0","packages":[{"registry":"npm","name":"@upstash/context7-mcp","version":"1.0.25","environmentVariables":[{"name":"CONTEXT7_API_KEY","description":"API key for authentication","format":"string","isSecret":true}]}],"tags":["docs"]},{"id":"io.github.modelcontextprotocol/server-filesystem","name":"Filesystem","description":"File operations","repository":{"url":"https://github.com/modelcontextprotocol/servers","source":"github"},"version":"1.0.0","packages":[{"registry":"npm","name":"@modelcontextprotocol/server-filesystem","version":"1.0.0"}]}],"nextCursor":null}""";

    public const string McpServerCtx =
        """{"id":"m_1","name":"context7","transport":"stdio","enabled":true,"source":"registry","command":"npx","args":["-y","@upstash/context7-mcp@1.0.25"],"env":{"CONTEXT7_API_KEY":"…6789"}}""";

    public const string SkillsRegistry =
        """[{"id":"anthropics/skills/pdf","name":"pdf","description":"PDF processing","source":"anthropics/skills"},{"id":"vercel-labs/skills/react-best-practices","name":"react-best-practices","description":"React best practices","source":"vercel-labs/skills"}]""";

    public const string SkillPdf =
        """{"id":"anthropics/skills/pdf","name":"pdf","enabled":true,"description":"PDF processing","source":"anthropics/skills"}""";

    public const string OneClosedSession =
        """{"sessions":[{"sessionId":"s_1","harness":"claude","accountId":"acc_1","projectPath":"C:\\proj","model":null,"state":"exited","pid":null,"lastEventAt":"2026-12-21T10:00:00.000Z","waitingForApproval":false,"createdAt":"2026-12-21T09:00:00.000Z","title":"План фриланса","endReason":"closed"}]}""";

    private readonly Dictionary<string, Func<RpcMessage, RpcMessage?>> _handlers = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<RpcMessage> _seen = Channel.CreateUnbounded<RpcMessage>();
    private readonly Task _loop;

    public FakeSupervisor(Action<FakeSupervisor>? configure = null)
    {
        On(Methods.Initialize, request => RpcMessage.Success(request.Id!.Value, Element(Handshake)));
        On("ping", request => RpcMessage.Success(request.Id!.Value, RpcMessage.EmptyObject));
        On(Methods.AccountsList, """{"accounts":[]}""");
        On(Methods.AccountsDetect, """{"accounts":[]}"""); // оболочка ищет аккаунты сама при подключении
        On(Methods.HarnessesStatus, """{"harnesses":[]}""");
        On(Methods.HarnessesCatalog, ClaudeCatalog);
        On(Methods.SessionList, """{"sessions":[]}""");
        On(Methods.EnvDetect, """{"tools":[]}""");
        On(Methods.DefaultsGet, """{"harness":"claude"}"""); // база харнеса не задана (R0.8a)
        On(Methods.McpList, """{"servers":[]}"""); // R0.8b/c: пустые реестры и статус по умолчанию — вкладки без ошибок
        On(Methods.SkillsList, """{"skills":[]}""");
        On(Methods.SupervisorStatus, SupervisorStatus);
        On(Methods.SupervisorLogsTail, SupervisorLog);
        On(Methods.StorageStats, StorageStats);
        On(Methods.SessionHistory, """{"events":[],"nextAfterSeq":null}"""); // прошлое — пусто (R0.5)
        On(Methods.SessionRename, """{}""");
        On(Methods.SessionArchive, """{}""");
        On(Methods.ProjectList, """{"projects":[]}""");
        configure?.Invoke(this);
        _loop = RunAsync();
    }

    public InMemoryTransport Transport { get; } = new();

    /// <summary>Все кадры клиента в порядке поступления: запросы и ответы на наши запросы.</summary>
    public ConcurrentQueue<RpcMessage> Requests { get; } = new();

    public void On(string method, Func<RpcMessage, RpcMessage?> handler) => _handlers[method] = handler;

    /// <summary>Обработчик «готовый результат».</summary>
    public void On(string method, string resultJson) => On(method, request => RpcMessage.Success(request.Id!.Value, Element(resultJson)));

    /// <summary>Уведомление от имени супервизора (прогресс установки, события) — в очередь клиента сейчас.</summary>
    public void Notify(string method, string paramsJson) => Transport.Send(RpcFraming.Encode(RpcMessage.Notification(method, Element(paramsJson))));

    /// <summary>Событие <c>session/event</c> от имени супервизора: kind первым (так требует union-читатель ProtocolJson), нагрузка плоско.</summary>
    public void Event(string sessionId, long seq, string kind, string payloadJson = "{}")
    {
        var payload = payloadJson == "{}" ? string.Empty : "," + payloadJson[1..^1];
        Notify(Methods.SessionEvent, $$"""{"kind":"{{kind}}","sessionId":"{{sessionId}}","seq":{{seq}},"at":"2026-12-25T14:00:00.{{seq % 1000:d3}}Z"{{payload}}}""");
    }

    /// <summary>Ответ на удержанный запрос (обработчик вернул null) — когда тесту нужно.</summary>
    public void Reply(RpcMessage request, string resultJson) => Transport.Send(RpcFraming.Encode(RpcMessage.Success(request.Id!.Value, Element(resultJson))));

    /// <summary>Ждёт первый запрос с этим методом (сообщения до него пропускаются; второй ждущий продолжает с места первого).</summary>
    public async Task<RpcMessage> WaitFor(string method)
    {
        await foreach (var message in _seen.Reader.ReadAllAsync(_stop.Token))
        {
            if (message.Method == method)
            {
                return message;
            }
        }

        throw new InvalidOperationException("Канал закрыт без запроса " + method);
    }

    public int Count(string method) => Requests.Count(r => r.Method == method);

    private static JsonElement Element(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private async Task RunAsync()
    {
        try
        {
            while (true)
            {
                var message = RpcFraming.Decode(await Transport.ReceiveAsync(_stop.Token))!;
                Requests.Enqueue(message);
                _seen.Writer.TryWrite(message);
                if (message.Id is null || message.Method is null)
                {
                    continue; // ответ оболочки на наш запрос — только запомнили
                }

                if (!_handlers.TryGetValue(message.Method, out var handler))
                {
                    Transport.Send(RpcFraming.Encode(RpcMessage.Failure(message.Id, RpcError.MethodNotFound(message.Method))));
                }
                else if (handler(message) is { } response)
                {
                    Transport.Send(RpcFraming.Encode(response));
                }
            }
        }
        catch (Exception e) when (e is OperationCanceledException or Rharness.Client.ChannelClosedException)
        {
            // стоп или транспорт закрыт тестом
        }
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        try
        {
            await _loop;
        }
        catch
        {
            // ожидаемо при отмене
        }

        Transport.Close();
    }
}
