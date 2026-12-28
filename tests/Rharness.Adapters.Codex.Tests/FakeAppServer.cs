using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Rharness.Adapters;

namespace Rharness.Adapters.Codex.Tests;

/// <summary>
/// Фейковый <c>codex app-server</c>: stdin — по строкам в канал (адаптер пишет JSON-RPC без «jsonrpc»), stdout — строки
/// от сценария и от теста (<see cref="EmitAsync"/>). <see cref="Respond"/> — ответ на каждый запрос адаптера (несколько строк:
/// результат и уведомления), как настоящий сервер. Код выхода и EOF — <see cref="End"/>.
/// </summary>
internal sealed class FakeAppServer : IHarnessProcess
{
    private readonly Channel<string> _stdout = Channel.CreateUnbounded<string>();
    private readonly Channel<string> _stdin = Channel.CreateUnbounded<string>();
    private readonly TaskCompletionSource<int> _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly StringBuilder _stdinText = new();

    public int Pid => 7373;

    public bool HasExited => _exit.Task.IsCompleted;

    public bool Disposed { get; private set; }

    public TextWriter Stdin { get; }

    public TextReader Stdout { get; }

    public TextReader Stderr { get; }

    /// <summary>Всё, что адаптер написал в stdin, построчно.</summary>
    public string StdinText => _stdinText.ToString();

    /// <summary>Строки stdin как они приходили — запросы адаптера по порядку.</summary>
    public List<string> Requests { get; } = [];

    /// <summary>Сколько ответов уже записано в stdout (после <see cref="Requests"/>) — тест ждёт ответ, прежде чем закрывать поток.</summary>
    public int Answers { get; private set; }

    /// <summary>Ответ сервера на строку запроса: несколько строк stdout (результат + уведомления).</summary>
    public Func<string, IEnumerable<string>>? Respond { get; set; }

    public FakeAppServer(string stderr = "")
    {
        Stdin = new RecordingWriter(this);
        Stdout = new LineReader(_stdout.Reader);
        Stderr = new StringReader(stderr);
        _ = Task.Run(AnswerAsync);
    }

    public Task<int> WaitForExitAsync(CancellationToken ct) => _exit.Task.WaitAsync(ct);

    /// <summary>Как kill-tree настоящего процесса: stdout закрывается, процесс считается вышедшим.</summary>
    public ValueTask DisposeAsync()
    {
        Disposed = true;
        _stdin.Writer.TryComplete();
        End(0);
        return ValueTask.CompletedTask;
    }

    internal void RecordLine(string line)
    {
        _stdinText.AppendLine(line);
        _stdin.Writer.TryWrite(line);
    }

    /// <summary>Уведомление сервера «в воздух» — как item/*, turn/*, входящий запрос прав.</summary>
    public Task EmitAsync(string line) => _stdout.Writer.WriteAsync(line).AsTask();

    /// <summary>EOF на stdout и выход с кодом — «процесс умер».</summary>
    public void End(int exitCode)
    {
        _stdout.Writer.TryComplete();
        _exit.TrySetResult(exitCode);
    }

    private async Task AnswerAsync()
    {
        await foreach (var line in _stdin.Reader.ReadAllAsync())
        {
            // запрос попадает в Requests только после ответа: WaitForFrameAsync «видит» кадр, когда ответ уже записан
            if (Respond is { } respond)
            {
                foreach (var answer in respond(line))
                {
                    await EmitAsync(answer);
                    Answers++;
                }
            }

            Requests.Add(line);
        }
    }

    /// <summary>Рукопожатие по документации: на initialize — пустой результат, на thread/start|resume — нить и её параметры.</summary>
    public static IEnumerable<string> Handshake(string line, string threadId = "thr_abc", string model = "gpt-5.4", string? approvalPolicy = null, string? sandbox = null)
    {
        switch (Method(line))
        {
            case "initialize":
                return [Result(line, """{"userAgent":"rharness","platformFamily":"windows","platformOs":"windows"}""")];
            case CodexProtocol.ThreadStart or CodexProtocol.ThreadResume:
                var thread = $$"""{"thread":{"id":"{{threadId}}","sessionId":"{{threadId}}","preview":"","ephemeral":false,"modelProvider":"openai","createdAt":1730910000,"model":"{{model}}","cwd":"C:\\work\\app","cliVersion":"0.180.0","status":{"type":"idle"},"turns":[]}""";
                var result = thread + $$""","model":"{{model}}","modelProvider":"openai","cwd":"C:\\work\\app","approvalPolicy":"{{approvalPolicy ?? "onRequest"}}","approvalsReviewer":"user","sandbox":{"type":"{{sandbox ?? "workspaceWrite"}}","writableRoots":["C:\\work\\app"],"networkAccess":false}""" + "}";
                return [Result(line, result), "{\"method\":\"thread/started\",\"params\":{\"thread\":{\"id\":\"" + threadId + "\"}}}"];
            case CodexProtocol.TurnStart:
                return [
                    "{\"method\":\"turn/started\",\"params\":{\"threadId\":\"" + threadId + "\",\"turn\":{\"id\":\"turn_1\",\"status\":\"inProgress\",\"items\":[],\"error\":null}}}",
                    Result(line, """{"turn":{"id":"turn_1","status":"inProgress","items":[],"error":null}}"""),
                ];
            case CodexProtocol.TurnInterrupt:
                return [Result(line, "{}")];
            default:
                return [];
        }
    }

    /// <summary>Ответ-результат с тем же id, что у запроса (id — число).</summary>
    public static string Result(string requestLine, string resultJson)
    {
        using var document = JsonDocument.Parse(requestLine);
        return $$"""{"id":{{document.RootElement.GetProperty("id").GetRawText()}},"result":{{resultJson}}}""";
    }

    public static string Method(string requestLine)
    {
        using var document = JsonDocument.Parse(requestLine);
        return document.RootElement.TryGetProperty("method", out var method) ? method.GetString() ?? string.Empty : string.Empty;
    }

    private sealed class RecordingWriter(FakeAppServer owner) : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;

        public override Task WriteLineAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default)
        {
            owner.RecordLine(buffer.ToString());
            return Task.CompletedTask;
        }
    }

    private sealed class LineReader(ChannelReader<string> lines) : TextReader
    {
        public override async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            try
            {
                return await lines.ReadAsync(cancellationToken);
            }
            catch (ChannelClosedException)
            {
                return null;
            }
        }

        public override int Read(char[] buffer, int index, int count) => 0;
    }
}

/// <summary>Завод фейкового app-server: один процесс на адаптер, доступен тесту после запуска.</summary>
internal sealed class FakeAppServerLauncher : IProcessLauncher
{
    public FakeAppServerLauncher(string stderr = "") => Server = new(stderr);

    public FakeAppServer Server { get; }

    public ProcessStart? Start { get; private set; }

    public IHarnessProcess Launch(ProcessStart start)
    {
        Start = start;
        return Server;
    }
}
