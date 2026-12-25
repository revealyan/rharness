using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>Обрыв транспорта и Dispose: ожидающие запросы получают ChannelClosedException с кодом выхода и хвостом stderr.</summary>
public class RpcConnectionCloseTests
{
    [Fact]
    public async Task ОбрывТранспорта_ОжидающийЗапросПолучаетChannelClosed_СКодомВыходаИStderr()
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport);
        connection.Start();

        var pending = connection.RequestAsync("hang", RpcMessage.EmptyObject, ClientTest.Ct);
        await transport.ReceiveAsync(ClientTest.Ct);
        transport.Close(3, "rharness-supervisor: упал");

        var error = await Assert.ThrowsAsync<ChannelClosedException>(() => pending.WaitAsync(ClientTest.Timeout, ClientTest.Ct));
        Assert.Equal(3, error.Closed.ExitCode);
        Assert.Equal("rharness-supervisor: упал", error.Closed.StderrTail);
        Assert.Contains("3", error.Message);

        var closed = await connection.Closed.WaitAsync(ClientTest.Timeout, ClientTest.Ct);
        Assert.Equal(3, closed.ExitCode);
    }

    [Fact]
    public async Task НесколькоОжидающих_ПолучаютКаждыйСвойChannelClosed()
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport);
        connection.Start();

        var first = connection.RequestAsync("a", RpcMessage.EmptyObject, ClientTest.Ct);
        var second = connection.RequestAsync("b", RpcMessage.EmptyObject, ClientTest.Ct);
        await transport.ReceiveAsync(ClientTest.Ct);
        await transport.ReceiveAsync(ClientTest.Ct);
        transport.Close();

        await Assert.ThrowsAsync<ChannelClosedException>(() => first.WaitAsync(ClientTest.Timeout, ClientTest.Ct));
        await Assert.ThrowsAsync<ChannelClosedException>(() => second.WaitAsync(ClientTest.Timeout, ClientTest.Ct));
    }

    [Fact]
    public async Task Dispose_ПокаЗапросЖдёт_ЗавершаетЕгоИЗакрываетТранспорт()
    {
        var transport = new InMemoryTransport();
        var connection = new RpcConnection(transport);
        connection.Start();

        var pending = connection.RequestAsync("hang", RpcMessage.EmptyObject, ClientTest.Ct);
        await transport.ReceiveAsync(ClientTest.Ct);
        await connection.DisposeAsync();

        await Assert.ThrowsAsync<ChannelClosedException>(() => pending.WaitAsync(ClientTest.Timeout, ClientTest.Ct));
        Assert.True(transport.IsClosed);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => connection.RequestAsync("x", RpcMessage.EmptyObject, ClientTest.Ct));
    }

    [Fact]
    public async Task ПослеОбрыва_НовыйЗапросПадаетСразу_АНеТаймаутом()
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport, TimeSpan.FromSeconds(30));
        connection.Start();
        transport.Close();
        await connection.Closed;

        await Assert.ThrowsAsync<IOException>(() => connection.RequestAsync("x", RpcMessage.EmptyObject, ClientTest.Ct));
    }
}
