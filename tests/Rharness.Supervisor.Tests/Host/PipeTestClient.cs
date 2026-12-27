using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using Rharness.Protocol;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// Клиент пары именованных пайпов для тестов standalone (R0.5b): как оболочка — открывает <c>.in</c> (клиент → сервер,
/// <see cref="PipeDirection.Out"/>), затем <c>.out</c> (сервер → клиент, <see cref="PipeDirection.In"/>), с таймаутом
/// (нет пайпа — сразу <see cref="IOException"/>, занят другим клиентом — <see cref="TimeoutException"/>). Кадр туда, кадр
/// обратно — та же рамка, что у оболочки (строка UTF-8, конец <c>\n</c>). Отключение — <see cref="Dispose"/>.
/// </summary>
internal sealed class PipeTestClient : IDisposable
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly NamedPipeClientStream _inbound;
    private readonly NamedPipeClientStream? _outbound;
    private readonly StreamReader? _reader;
    private readonly StreamWriter _writer;

    /// <param name="timeoutMs">Сколько ждать подключения: сервер слушает — сразу; занят другим клиентом или нет — таймаут.</param>
    /// <param name="openOutbound">false — открыть только <c>.in</c>: клиент, который не открыл <c>.out</c> (проверка сброса пары).</param>
    public PipeTestClient(string pipeName, int timeoutMs = 5000, bool openOutbound = true)
    {
        _inbound = new NamedPipeClientStream(".", SupervisorPipeName.Inbound(pipeName), PipeDirection.Out, PipeOptions.Asynchronous);
        _inbound.Connect(timeoutMs);
        try
        {
            if (openOutbound)
            {
                _outbound = new NamedPipeClientStream(".", SupervisorPipeName.Outbound(pipeName), PipeDirection.In, PipeOptions.Asynchronous);
                _outbound.Connect(timeoutMs);
                _reader = new StreamReader(_outbound, Utf8, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);
            }

            _writer = new StreamWriter(_inbound, Utf8, bufferSize: 4096, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
        }
        catch
        {
            _inbound.Dispose();
            _outbound?.Dispose();
            throw;
        }
    }

    public bool IsConnected => _inbound.IsConnected;

    /// <summary>Как оболочка: реальный супервизор поднимается не мгновенно (пайпов ещё нет) — повторяем до <paramref name="timeout"/>.</summary>
    public static async Task<PipeTestClient> ConnectAsync(string pipeName, TimeSpan timeout, CancellationToken ct = default)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var left = timeout - watch.Elapsed;
            try
            {
                return new PipeTestClient(pipeName, (int)Math.Max(1, left.TotalMilliseconds));
            }
            catch (Exception e) when (e is IOException or TimeoutException)
            {
                if (left <= TimeSpan.Zero)
                {
                    throw;
                }

                await Task.Delay(100, ct).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Кадр (JSON-строка) серверу; конечный <c>\n</c> добавляется при необходимости.</summary>
    public void Send(string json)
    {
        _writer.Write(json.TrimEnd('\r', '\n') + "\n");
        _writer.Flush();
    }

    public void Send(RpcMessage message) => Send(RpcFraming.Encode(message));

    /// <summary>Строка без <c>\n</c>; null — сервер закрыл соединение (EOF).</summary>
    public async Task<string?> ReadLineAsync(TimeSpan? timeout = null) =>
        await (_reader ?? throw new InvalidOperationException("клиент без .out")).ReadLineAsync().WaitAsync(timeout ?? TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken).ConfigureAwait(false);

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

    /// <summary>Отключение; сервер мог закрыть пайпы раньше (shutdown, несовпадение версии, сброс) — сброс буфера тогда обрывается, это не ошибка.</summary>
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

        _reader?.Dispose();
        _inbound.Dispose();
        _outbound?.Dispose();
    }
}
