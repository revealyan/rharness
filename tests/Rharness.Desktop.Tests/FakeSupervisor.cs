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
