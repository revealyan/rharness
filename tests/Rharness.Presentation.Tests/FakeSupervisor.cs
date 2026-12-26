using System.Collections.Concurrent;
using System.Threading.Channels;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>
/// Фиктивный супервизор на строках (по образцу Client.Tests): читает кадры клиента из <see cref="InMemoryTransport"/>,
/// отвечает по реестру обработчиков (метод → готовый ответ; null — промолчать), метод без обработчика — -32601.
/// По умолчанию отвечают <c>initialize</c>, <c>ping</c> (барьер) и «пустые» списки (accounts/list, harnesses/status,
/// harnesses/catalog, session/list, env/detect) — чтобы приложение подключалось без лишней настройки; тесты
/// перекрывают обработчики своими. Всё, что пришло, — в <see cref="Requests"/>.
/// </summary>
internal sealed class FakeSupervisor : IAsyncDisposable
{
    private const string Handshake =
        """{"protocolVersion":"1","supervisorVersion":"0.1.0","encoding":"json","capabilities":["harnesses.install","accounts.login","env.detect","approval.interactive"]}""";

    /// <summary>Handshake супервизора с R0.8a: аккаунты по ключу и база харнеса.</summary>
    public const string HandshakeKeyAccounts =
        """{"protocolVersion":"1","supervisorVersion":"0.1.0","encoding":"json","capabilities":["harnesses.install","accounts.login","env.detect","approval.interactive","accounts.apiKey","defaults"]}""";

    /// <summary>Handshake супервизора с R0.8b/c: реестры MCP/skills, lifecycle, хранение, лимиты.</summary>
    public const string HandshakeR08 =
        """{"protocolVersion":"1","supervisorVersion":"0.3.1","encoding":"json","capabilities":["harnesses.install","accounts.login","env.detect","approval.interactive","accounts.apiKey","defaults","supervisor.lifecycle","storage.admin","accounts.usage"]}""";

    /// <summary>База не задана — ответ <c>defaults/get</c> по умолчанию.</summary>
    public const string NoDefaults =
        """{"harness":"claude"}""";

    /// <summary>R0.8c: статус и хвост лога супервизора по умолчанию.</summary>
    public const string SupervisorStatus =
        """{"mode":"child","pid":4242,"version":"0.3.1","startedAt":"2026-12-26T10:00:00.000Z","uptimeMs":3725000,"dataDir":"C:\\tmp\\rh","dbPath":"C:\\tmp\\rh\\rharness.db","sessionsLive":1,"logPath":null}""";

    public const string SupervisorLog =
        """{"lines":["[10:00:00] supervisor started","[10:00:01] claude 2.1.354 ready"]}""";

    public const string StorageStats =
        """{"dbPath":"C:\\tmp\\rh\\rharness.db","dbSizeBytes":524288,"sessions":{"live":1,"closed":3,"exited":2},"events":1200,"oldestEventAt":"2026-12-20T08:00:00.000Z"}""";

    /// <summary>R0.8b: пустые реестры и списки.</summary>
    public const string McpRegistryContext7 =
        """{"entries":[{"id":"io.github.upstash/context7","name":"Context7","description":"Up-to-date code docs for any prompt","repository":{"url":"https://github.com/upstash/context7","source":"github"},"version":"1.0.0","packages":[{"registry":"npm","name":"@upstash/context7-mcp","version":"1.0.25","environmentVariables":[{"name":"CONTEXT7_API_KEY","description":"API key for authentication","format":"string","isSecret":true}]}],"tags":["docs"]}],"nextCursor":null}""";

    public const string McpServerCtx =
        """{"id":"m_1","name":"ctx","transport":"stdio","enabled":true,"source":"registry","command":"npx","args":["-y","@upstash/context7-mcp@1.0.25"],"env":{"CONTEXT7_API_KEY":"…6789"}}""";

    public const string SkillsRegistry =
        """[{"id":"anthropics/skills/pdf","name":"pdf","description":"PDF processing","source":"anthropics/skills"},{"id":"vercel-labs/skills/react-best-practices","name":"react-best-practices","description":"React best practices","source":"vercel-labs/skills"}]""";

    public const string SkillPdf =
        """{"id":"anthropics/skills/pdf","name":"pdf","enabled":true,"description":"PDF processing","source":"anthropics/skills","path":"C:\\tmp\\rh\\skills\\.claude\\skills\\anthropics__skills__pdf"}""";

    public const string ClaudeCatalog =
        """{"harnesses":[{"name":"claude","title":"Claude Code","version":"2.1.354","sizeBytes":123456}]}""";

    public const string ClaudeNotInstalled =
        """{"harnesses":[{"name":"claude","state":"notInstalled","capabilities":[]}]}""";

    public const string ClaudeInstalled =
        """{"harnesses":[{"name":"claude","state":"installed","installedVersion":"2.1.354","path":"C:\\h\\claude.cmd","capabilities":["thinking","usage","fileEdit","command","approval","interrupt"]}]}""";

    private readonly Dictionary<string, Func<RpcMessage, RpcMessage?>> _handlers = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;

    public FakeSupervisor(Action<FakeSupervisor>? configure = null)
    {
        On(Methods.Initialize, request => RpcMessage.Success(request.Id!.Value, PresentationTest.Element(Handshake)));
        On("ping", request => RpcMessage.Success(request.Id!.Value, RpcMessage.EmptyObject));
        On(Methods.AccountsList, request => Ok(request, """{"accounts":[]}"""));
        On(Methods.HarnessesStatus, request => Ok(request, """{"harnesses":[]}"""));
        On(Methods.HarnessesCatalog, request => Ok(request, ClaudeCatalog));
        On(Methods.SessionList, request => Ok(request, """{"sessions":[]}"""));
        On(Methods.EnvDetect, request => Ok(request, """{"tools":[]}"""));
        On(Methods.DefaultsGet, request => Ok(request, NoDefaults)); // R0.8a: база харнеса — не задана
        On(Methods.McpList, """{"servers":[]}"""); // R0.8b/c: пустые реестры и статус по умолчанию — вкладки без ошибок
        On(Methods.SkillsList, """{"skills":[]}""");
        On(Methods.SupervisorStatus, SupervisorStatus);
        On(Methods.SupervisorLogsTail, SupervisorLog);
        On(Methods.StorageStats, StorageStats);
        configure?.Invoke(this);
        _loop = RunAsync();
    }

    public InMemoryTransport Transport { get; } = new();

    /// <summary>Все кадры клиента в порядке поступления: запросы и ответы на наши запросы.</summary>
    public ConcurrentQueue<RpcMessage> Requests { get; } = new();

    public void On(string method, Func<RpcMessage, RpcMessage?> handler) => _handlers[method] = handler;

    /// <summary>Обработчик «готовый результат».</summary>
    public void On(string method, string resultJson) => On(method, request => Ok(request, resultJson));

    public static RpcMessage Ok(RpcMessage request, string resultJson) => RpcMessage.Success(request.Id!.Value, PresentationTest.Element(resultJson));

    public static RpcMessage Fail(RpcMessage request, int code, string message, string? dataJson = null) =>
        RpcMessage.Failure(request.Id, RpcErrorFor(code, message, dataJson));

    public void Reply(RpcMessage request, RpcMessage response) => Transport.Send(RpcFraming.Encode(response));

    public void Notify(string method, string paramsJson) => Transport.Send(PresentationTest.Notify(method, paramsJson));

    /// <summary>Событие <c>session/event</c> от имени супервизора.</summary>
    public void Event(string sessionId, long seq, string kind, string payloadJson = "{}") =>
        Notify(Methods.SessionEvent, PresentationTest.EventParams(sessionId, seq, kind, payloadJson));

    public void Close(int? exitCode = 0, string? stderrTail = null) => Transport.Close(exitCode, stderrTail);

    /// <summary>Первый запрос клиента с этим методом.</summary>
    public RpcMessage Request(string method) => Requests.First(r => r.Method == method);

    /// <summary>Последний запрос клиента с этим методом (R0.8d: повторные defaults/set, storage/prune).</summary>
    public RpcMessage LastRequest(string method) => Requests.Last(r => r.Method == method);

    public int Count(string method) => Requests.Count(r => r.Method == method);

    private static RpcError RpcErrorFor(int code, string message, string? dataJson) =>
        new(code, message, dataJson is null ? null : PresentationTest.Element(dataJson));

    private async Task RunAsync()
    {
        try
        {
            while (true)
            {
                var message = PresentationTest.Decode(await Transport.ReceiveAsync(_stop.Token));
                Requests.Enqueue(message);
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
