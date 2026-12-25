using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>Рамка канала на строках (docs/protocol.md, разделы 1–2): битая строка, пустая, CRLF, два сообщения, неблокирующая обработка, конец stdin, -32001 → код 3.</summary>
public class RpcHostTests
{
    private const string InitializeWithoutClient = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"1"}}""";

    [Fact]
    public async Task БитаяСтрока_Ответ32700БезId()
    {
        var (code, responses) = await HostTest.RunAsync("""{"jsonrpc":"2.0","id":3""");
        Assert.Equal(RpcHost.ExitCodeEof, code);
        var response = Assert.Single(responses);
        Assert.Null(response.Id);
        Assert.Equal((int)RpcErrorCode.ParseError, response.Error!.Code);
    }

    [Fact]
    public async Task МассивВместоОбъекта_Ответ32600БезId()
    {
        var (_, responses) = await HostTest.RunAsync("[1,2]");
        var response = Assert.Single(responses);
        Assert.Null(response.Id);
        Assert.Equal((int)RpcErrorCode.InvalidRequest, response.Error!.Code);
    }

    [Fact]
    public async Task ПустыеСтроки_Игнорируются()
    {
        var (code, responses) = await HostTest.RunAsync("\n\n   \n\r\n");
        Assert.Equal(RpcHost.ExitCodeEof, code);
        Assert.Empty(responses);
    }

    [Fact]
    public async Task Crlf_Толерантен_ИClientInfoНеОбязателен()
    {
        var (_, responses) = await HostTest.RunAsync(InitializeWithoutClient + "\r\n");
        var response = Assert.Single(responses);
        Assert.Equal(1, response.Id);
        Assert.Equal(ProtocolInfo.Version, response.Result(ProtocolJson.Wire.InitializeResult).ProtocolVersion);
    }

    [Fact]
    public async Task ДваСообщения_ДваОтветаПоСвоимId()
    {
        var (_, responses) = await HostTest.RunAsync(
            InitializeWithoutClient + "\n" + """{"jsonrpc":"2.0","id":2,"method":"session/list"}""" + "\n");
        Assert.Equal(2, responses.Count);
        Assert.Equal(ProtocolInfo.Version, responses.Find(1).Result(ProtocolJson.Wire.InitializeResult).ProtocolVersion);
        Assert.Empty(responses.Find(2).Result(ProtocolJson.Wire.SessionListResult).Sessions);
    }

    [Fact]
    public async Task ДолгийОбработчикНеБлокируетЧтение_ИЕгоДожидаются()
    {
        var router = new MethodRouter(SupervisorInfo.Handshake());
        var release = new TaskCompletionSource();
        var listHandled = new TaskCompletionSource();
        router.Register<SessionSendMessageParams, EmptyResult>(Methods.SessionSendMessage, async (_, ct) =>
        {
            await release.Task.WaitAsync(ct);
            return new EmptyResult();
        });
        router.Register<EmptyResult, SessionListResult>(Methods.SessionList, _ =>
        {
            listHandled.TrySetResult();
            return new SessionListResult([]);
        });

        var output = new StringWriter();
        var writer = new RpcWriter(output);
        var send = """{"jsonrpc":"2.0","id":2,"method":"session/sendMessage","params":{"sessionId":"s","text":"x"}}""";
        var list = """{"jsonrpc":"2.0","id":3,"method":"session/list"}""";
        var host = new RpcHost(new StringReader(HostTest.Initialize + "\n" + send + "\n" + list + "\n"), writer, router, new OutboundCalls(writer));

        var run = host.RunAsync(TestContext.Current.CancellationToken);
        await listHandled.Task;

        // список обработан, хотя send ещё ждёт; EOF не завершает работу, пока обработчик не закончит
        Assert.False(run.IsCompleted);
        release.SetResult();
        Assert.Equal(RpcHost.ExitCodeEof, await run);
        Assert.Equal(3, RpcFraming.DecodeAll(output.ToString()).Count);
    }

    [Fact]
    public async Task НесовпадениеВерсии_Код3_ИЧтениеОстанавливается()
    {
        var (code, responses) = await HostTest.RunAsync(
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2"}}""" + "\n" +
            """{"jsonrpc":"2.0","id":2,"method":"session/list"}""" + "\n");
        Assert.Equal(RpcHost.ExitCodeProtocolMismatch, code);
        var response = Assert.Single(responses);
        Assert.Equal((int)RpcErrorCode.ProtocolVersionMismatch, response.Error!.Code);
    }

    [Fact]
    public async Task ОтветОболочкиНаИсходящийЗапрос_УходитВOutboundCalls()
    {
        var output = new StringWriter();
        var writer = new RpcWriter(output);
        var outbound = new OutboundCalls(writer);
        var approval = outbound.RequestApprovalAsync(new("a_01", "s_7f3a", "Bash", null, "Запустить", 10_000), CancellationToken.None);
        var request = Assert.Single(RpcFraming.DecodeAll(output.ToString()));

        // подтверждение result:null на наш запрос — по id, без method
        var ack = $$"""{"jsonrpc":"2.0","id":{{request.Id}},"result":null}""" + "\n";
        var host = new RpcHost(new StringReader(ack), writer, SupervisorMethods.CreateRouter(), outbound);
        Assert.Equal(RpcHost.ExitCodeEof, await host.RunAsync(TestContext.Current.CancellationToken));

        Assert.False(approval.IsCompleted);
        Assert.True(outbound.ResolveApproval("a_01", ApprovalDecision.Allow));
        Assert.Equal(ApprovalDecision.Allow, (await approval).Decision);
    }
}
