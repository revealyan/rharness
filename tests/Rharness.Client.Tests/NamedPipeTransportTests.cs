using System.IO.Pipes;
using System.Text;
using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>
/// Тестовый сервер пары пайпов (R0.5b) для клиента: как супервизор — слушает <c>.in</c> и <c>.out</c>, принимает пару,
/// читает кадры, пишет кадры, закрывает — но без JSON-RPC. Буферы явные (как у супервизора): с нулевым буфером запись
/// на этой машине не завершается, пока клиент не прочтёт.
/// </summary>
internal sealed class PipeTestServer : IDisposable
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly NamedPipeServerStream _inbound;
    private readonly NamedPipeServerStream _outbound;
    private StreamReader? _reader;
    private StreamWriter? _writer;

    public PipeTestServer(string baseName)
    {
        _inbound = Create(SupervisorPipeName.Inbound(baseName), PipeDirection.In);
        _outbound = Create(SupervisorPipeName.Outbound(baseName), PipeDirection.Out);
    }

    private static NamedPipeServerStream Create(string name, PipeDirection direction) =>
        new(name, direction, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, 64 * 1024, 64 * 1024);

    /// <summary>Принимает пару в порядке протокола: сначала <c>.in</c>, затем <c>.out</c>.</summary>
    public async Task AcceptAsync(CancellationToken ct = default)
    {
        await _inbound.WaitForConnectionAsync(ct);
        await _outbound.WaitForConnectionAsync(ct);
        _reader = new StreamReader(_inbound, Utf8, false, 4096, leaveOpen: true);
        _writer = new StreamWriter(_outbound, Utf8, 4096, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
    }

    /// <summary>Кадр от клиента без <c>\n</c>; null — EOF (клиент отключился).</summary>
    public async Task<string?> ReadLineAsync(CancellationToken ct = default) =>
        await (_reader ?? throw new InvalidOperationException("AcceptAsync")).ReadLineAsync(ct);

    public Task WriteAsync(string frame, CancellationToken ct = default) =>
        (_writer ?? throw new InvalidOperationException("AcceptAsync")).WriteAsync((frame.TrimEnd('\r', '\n') + "\n").AsMemory(), ct);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            _writer?.Dispose(); // Flush по оборванной трубе бросает — это норма, трубы дальше закрываем сами
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            // клиент уже ушёл или труба закрыта
        }

        _reader?.Dispose();
        _inbound.Dispose();
        _outbound.Dispose();
    }

    private int _disposed;
}

/// <summary><see cref="NamedPipeTransport"/> (R0.5b): пара пайпов, таймаут подключения, кадры туда/обратно, разрыв — <see cref="TransportClosed"/> без кода, отключение — EOF у сервера, занято другим клиентом — таймаут.</summary>
public class NamedPipeTransportTests
{
    private static string NewName() => "rharness-client-tests-" + Guid.NewGuid().ToString("N");

    [Fact]
    public async Task НетПайпов_TimeoutException_ЗаТаймаут()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await Assert.ThrowsAsync<TimeoutException>(() => NamedPipeTransport.ConnectAsync(NewName(), TimeSpan.FromMilliseconds(400), ClientTest.Ct));
        Assert.True(watch.Elapsed >= TimeSpan.FromMilliseconds(350), watch.Elapsed.ToString());
    }

    [Fact]
    public async Task КадрыТудаОбратно_ЗакрытиеСервером_ClosedБезКода()
    {
        var name = NewName();
        using var server = new PipeTestServer(name);
        var accepting = server.AcceptAsync(ClientTest.Ct);
        await using var transport = await NamedPipeTransport.ConnectAsync(name, ClientTest.Timeout, ClientTest.Ct);
        await accepting;

        var request = ClientTest.Ok(1, """{"x":1}""") + "\n"; // кадр целиком, с \n — как кодирует RpcFraming
        await transport.WriteAsync(request, ClientTest.Ct);
        Assert.Equal(request.TrimEnd('\n'), await server.ReadLineAsync(ClientTest.Ct)); // на сервер пришла та же строка

        var first = ClientTest.Notify("session/event", """{"sessionId":"s_1"}""");
        var second = ClientTest.Ok(2, "{}");
        await server.WriteAsync(first, ClientTest.Ct); // два кадра, пока клиент ещё не читает — буфер пайпа держит
        await server.WriteAsync(second, ClientTest.Ct);
        var reading = ReadAllAsync(transport); // цикл чтения клиента живёт, как у RpcConnection
        await Task.Delay(200, ClientTest.Ct);
        server.Dispose(); // супервизор «вышел»: труба оборвана → EOF у читателя → Closed
        var closed = await transport.Closed.WaitAsync(ClientTest.Timeout, ClientTest.Ct);
        Assert.Null(closed.ExitCode); // чужой процесс — код выхода не виден
        Assert.Equal([first, second], await reading.WaitAsync(ClientTest.Timeout, ClientTest.Ct));
    }

    private static async Task<List<string>> ReadAllAsync(NamedPipeTransport transport)
    {
        var frames = new List<string>();
        await foreach (var frame in transport.ReadAsync(ClientTest.Ct))
        {
            frames.Add(frame);
        }

        return frames;
    }

    [Fact]
    public async Task Отключение_СерверВидитEOF_ЧтениеКлиентаЗаканчивается()
    {
        var name = NewName();
        using var server = new PipeTestServer(name);
        var accepting = server.AcceptAsync(ClientTest.Ct);
        var transport = await NamedPipeTransport.ConnectAsync(name, ClientTest.Timeout, ClientTest.Ct);
        await accepting;
        var reading = transport.ReadAsync(ClientTest.Ct).GetAsyncEnumerator(ClientTest.Ct);
        var moved = reading.MoveNextAsync().AsTask(); // читатель висит

        await transport.DisposeAsync();
        Assert.Null(await server.ReadLineAsync(ClientTest.Ct)); // EOF на .in
        Assert.False(await moved.WaitAsync(ClientTest.Timeout, ClientTest.Ct)); // цикл чтения клиента закончился
        Assert.Null((await transport.Closed.WaitAsync(ClientTest.Timeout, ClientTest.Ct)).ExitCode);
        await reading.DisposeAsync();
    }

    [Fact]
    public async Task ЗанятоДругимКлиентом_TimeoutException()
    {
        var name = NewName();
        using var server = new PipeTestServer(name);
        var accepting = server.AcceptAsync(ClientTest.Ct);
        await using var first = await NamedPipeTransport.ConnectAsync(name, ClientTest.Timeout, ClientTest.Ct);
        await accepting;

        await Assert.ThrowsAsync<TimeoutException>(() => NamedPipeTransport.ConnectAsync(name, TimeSpan.FromMilliseconds(500), ClientTest.Ct));
    }
}
