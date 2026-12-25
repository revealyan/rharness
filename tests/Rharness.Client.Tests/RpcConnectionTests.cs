using System.Diagnostics;
using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>Запрос/ответ по id на фейковом транспорте: конверт, неотсортированные ответы, ошибка с кодом и data, таймаут.</summary>
public class RpcConnectionTests
{
    [Fact]
    public async Task Запрос_НесётIdParams_ОтветСопоставляетсяПоId()
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport);
        connection.Start();

        var pending = connection.RequestAsync("harnesses/catalog", RpcMessage.EmptyObject, ClientTest.Ct);
        var request = ClientTest.Decode(await transport.ReceiveAsync(ClientTest.Ct));
        Assert.Equal("2.0", request.Jsonrpc);
        Assert.Equal(1, request.Id);
        Assert.Equal("harnesses/catalog", request.Method);
        Assert.True(ClientTest.SameJson(ClientTest.Element("{}"), ClientTest.Params(request)));

        transport.Send(ClientTest.Ok(1, """{"harnesses":[{"name":"claude"}]}"""));
        var result = await pending.WaitAsync(ClientTest.Timeout, ClientTest.Ct);
        Assert.True(ClientTest.SameJson(ClientTest.Element("""{"harnesses":[{"name":"claude"}]}"""), result!.Value));
    }

    [Fact]
    public async Task ОтветыВОбратномПорядке_КаждыйЗапросПолучаетСвоё()
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport);
        connection.Start();

        var first = connection.RequestAsync("slow", RpcMessage.EmptyObject, ClientTest.Ct);
        var second = connection.RequestAsync("fast", RpcMessage.EmptyObject, ClientTest.Ct);
        var idSlow = ClientTest.Decode(await transport.ReceiveAsync(ClientTest.Ct)).Id!.Value;
        var idFast = ClientTest.Decode(await transport.ReceiveAsync(ClientTest.Ct)).Id!.Value;
        Assert.Equal(1, idSlow);
        Assert.Equal(2, idFast);

        transport.Send(ClientTest.Ok(idFast, """{"who":"fast"}"""));
        transport.Send(ClientTest.Ok(idSlow, """{"who":"slow"}"""));
        Assert.Equal("slow", (await first.WaitAsync(ClientTest.Timeout, ClientTest.Ct))!.Value.GetProperty("who").GetString());
        Assert.Equal("fast", (await second.WaitAsync(ClientTest.Timeout, ClientTest.Ct))!.Value.GetProperty("who").GetString());
    }

    [Fact]
    public async Task ОшибкаОтвета_RpcExceptionСКодомИData()
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport);
        connection.Start();

        var pending = connection.RequestAsync("harnesses/status", RpcMessage.EmptyObject, ClientTest.Ct);
        transport.Send(ClientTest.Fail(1, -32003, "harness not installed", """{"harness":"codex"}"""));

        var error = await Assert.ThrowsAsync<RpcException>(() => pending.WaitAsync(ClientTest.Timeout, ClientTest.Ct));
        Assert.Equal(-32003, error.Code);
        Assert.True(error.Is(RpcErrorCode.HarnessNotInstalled));
        Assert.Equal("codex", error.Details!.Value.GetProperty("harness").GetString());
        Assert.Contains("harness not installed", error.Message);
    }

    [Fact]
    public async Task Таймаут_ОжиданиеЗавершается_ПозднийОтветНеРоняетКанал()
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport, TimeSpan.FromMilliseconds(50));
        connection.Start();

        var clock = Stopwatch.StartNew();
        await Assert.ThrowsAsync<TimeoutException>(() => connection.RequestAsync("hang", RpcMessage.EmptyObject, ClientTest.Ct));
        Assert.True(clock.Elapsed < ClientTest.Timeout);

        var late = ClientTest.Decode(await transport.ReceiveAsync(ClientTest.Ct));
        transport.Send(ClientTest.Ok(late.Id!.Value, "{}")); // поздний ответ на уже закрытый id — игнор

        var next = connection.RequestAsync("fast", RpcMessage.EmptyObject, ClientTest.Ct);
        var idNext = ClientTest.Decode(await transport.ReceiveAsync(ClientTest.Ct)).Id!.Value;
        transport.Send(ClientTest.Ok(idNext, """{"ok":true}"""));
        Assert.True((await next.WaitAsync(ClientTest.Timeout, ClientTest.Ct))!.Value.GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task ОтветНаЧужойId_Игнорируется()
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport);
        connection.Start();

        transport.Send(ClientTest.Ok(99, """{"stray":true}"""));
        var pending = connection.RequestAsync("x", RpcMessage.EmptyObject, ClientTest.Ct);
        var id = ClientTest.Decode(await transport.ReceiveAsync(ClientTest.Ct)).Id!.Value;
        Assert.Equal(1, id);
        transport.Send(ClientTest.Ok(id, """{"mine":true}"""));
        Assert.True((await pending.WaitAsync(ClientTest.Timeout, ClientTest.Ct))!.Value.GetProperty("mine").GetBoolean());
    }
}
