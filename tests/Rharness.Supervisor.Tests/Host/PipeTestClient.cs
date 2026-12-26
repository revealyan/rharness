using System.IO.Pipes;
using System.Text;
using Rharness.Protocol;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// Клиент именованного пайпа для тестов standalone (R0.5b): подключение с таймаутом (нет пайпа или занято → <see cref="TimeoutException"/>),
/// кадр туда, кадр обратно — та же рамка, что у оболочки (строка UTF-8, конец <c>\n</c>). Отключение — <see cref="Dispose"/>.
/// </summary>
internal sealed class PipeTestClient : IDisposable
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly NamedPipeClientStream _pipe;
    private readonly StreamReader _reader;
    private readonly StreamWriter _writer;

    /// <param name="timeoutMs">Сколько ждать подключения: сервер слушает — сразу; занят другим клиентом или нет — таймаут.</param>
    public PipeTestClient(string pipeName, int timeoutMs = 5000)
    {
        _pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        _pipe.Connect(timeoutMs);
        _reader = new StreamReader(_pipe, Utf8, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);
        _writer = new StreamWriter(_pipe, Utf8, bufferSize: 4096, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
    }

    public bool IsConnected => _pipe.IsConnected;

    /// <summary>Кадр (JSON-строка) серверу; конечный <c>\n</c> добавляется при необходимости.</summary>
    public void Send(string json)
    {
        _writer.Write(json.TrimEnd('\r', '\n') + "\n");
        _writer.Flush();
    }

    public void Send(RpcMessage message) => Send(RpcFraming.Encode(message));

    /// <summary>Строка без <c>\n</c>; null — сервер закрыл соединение (EOF).</summary>
    public async Task<string?> ReadLineAsync(TimeSpan? timeout = null) =>
        await _reader.ReadLineAsync().WaitAsync(timeout ?? TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken).ConfigureAwait(false);

    /// <summary>Следующий кадр сервера; EOF — <see cref="IOException"/> (тест ждал ответ, а канал закрылся).</summary>
    public async Task<RpcMessage> ReceiveAsync(TimeSpan? timeout = null) =>
        RpcFraming.Decode(await ReadLineAsync(timeout).ConfigureAwait(false) ?? throw new IOException("сервер закрыл пайп"))!;

    /// <summary>Запрос метода и ответ на него.</summary>
    public async Task<RpcMessage> CallAsync(long id, string method, string parms = "{}")
    {
        Send(RpcMessage.Request(id, method, HostTest.Element(parms)));
        return await ReceiveAsync().ConfigureAwait(false);
    }

    /// <summary>Рукопожатие от имени оболочки (версия <see cref="ProtocolInfo.Version"/>).</summary>
    public Task<RpcMessage> InitializeAsync(long id = 1) =>
        CallAsync(id, Methods.Initialize, """{"protocolVersion":"1","clientInfo":{"name":"tests","version":"0"}}""");

    /// <summary>Отключение; сервер мог закрыть пайп раньше (shutdown, несовпадение версии) — сброс буфера тогда обрывается, это не ошибка.</summary>
    public void Dispose()
    {
        try
        {
            _writer.Dispose();
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            // труба уже оборвана
        }

        _reader.Dispose();
        _pipe.Dispose();
    }
}
