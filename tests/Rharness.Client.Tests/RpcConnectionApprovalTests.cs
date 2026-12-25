using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>
/// Запрос прав (раздел 5): <c>approval/request</c> → событие + подтверждение <c>result: null</c>; решение — отдельным
/// <c>approval/respond</c>. Запросы супервизора идут с его счётчиком id — с нашим не пересекаются.
/// </summary>
public class RpcConnectionApprovalTests
{
    private const string ApprovalRequest =
        """{"jsonrpc":"2.0","id":101,"method":"approval/request","params":{"approvalId":"a_01","sessionId":"s_7f3a","tool":"Bash","input":{"command":"dotnet test"},"description":"Запустить команду: dotnet test","timeoutMs":300000}}""";

    [Fact]
    public async Task ApprovalRequest_СобытиеИПодтверждениеResultNull_РешениеОтдельнымМетодом()
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport);
        connection.Start();
        var asked = new TaskCompletionSource<ApprovalRequestParams>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.ApprovalRequested += asked.SetResult;

        transport.Send(ApprovalRequest);
        var rawAck = await transport.ReceiveAsync(ClientTest.Ct);
        Assert.Contains("\"result\":null", rawAck); // на проводе — именно JSON null (раздел 5)
        var ack = ClientTest.Decode(rawAck);
        Assert.Equal(101, ack.Id); // его id, не наш
        Assert.Null(ack.Method);
        Assert.Null(ack.Error);

        var request = await asked.Task.WaitAsync(ClientTest.Timeout, ClientTest.Ct);
        Assert.Equal("a_01", request.ApprovalId);
        Assert.Equal("s_7f3a", request.SessionId);
        Assert.Equal("Bash", request.Tool);
        Assert.Equal("dotnet test", request.Input!.Value.GetProperty("command").GetString());
        Assert.Equal("Запустить команду: dotnet test", request.Description);
        Assert.Equal(300000, request.TimeoutMs);

        var responding = connection.RespondApprovalAsync("a_01", ApprovalDecision.AllowForSession, ClientTest.Ct);
        var respond = ClientTest.Decode(await transport.ReceiveAsync(ClientTest.Ct));
        Assert.Equal(1, respond.Id); // наш первый запрос — счётчики независимы
        Assert.Equal("approval/respond", respond.Method);
        Assert.True(ClientTest.SameJson(
            ClientTest.Element("""{"approvalId":"a_01","decision":"allowForSession"}"""),
            ClientTest.Params(respond)));
        transport.Send(ClientTest.Ok(1, "{}"));
        await responding.WaitAsync(ClientTest.Timeout, ClientTest.Ct);
    }

    [Fact]
    public async Task ApprovalRequest_БезПодписчика_ОтвечаетОшибкой_ЧтобыСупервизорНеЖдалТаймаут()
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport);
        connection.Start();

        transport.Send(ApprovalRequest);
        var ack = ClientTest.Decode(await transport.ReceiveAsync(ClientTest.Ct));
        Assert.Equal(101, ack.Id);
        Assert.Equal((int)RpcErrorCode.InternalServerError, ack.Error!.Code);
    }

    [Fact]
    public async Task НеизвестныйЗапросСупервизора_Минус32601()
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport);
        connection.Start();

        transport.Send("""{"jsonrpc":"2.0","id":7,"method":"telemetry/ping","params":{}}""");
        var reply = ClientTest.Decode(await transport.ReceiveAsync(ClientTest.Ct));
        Assert.Equal(7, reply.Id);
        Assert.Equal((int)RpcErrorCode.MethodNotFound, reply.Error!.Code);
        Assert.Equal("telemetry/ping", reply.Error.Data!.Value.GetProperty("method").GetString());
    }

    [Fact]
    public async Task ОшибкаApprovalExpired_НаПозднийRespond_Пробрасывается()
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport);
        connection.Start();

        var responding = connection.RespondApprovalAsync("a_late", ApprovalDecision.Allow, ClientTest.Ct);
        var id = ClientTest.Decode(await transport.ReceiveAsync(ClientTest.Ct)).Id!.Value;
        transport.Send(ClientTest.Fail(id, -32013, "Approval expired", """{"approvalId":"a_late","decision":"deny"}"""));

        var error = await Assert.ThrowsAsync<RpcException>(() => responding.WaitAsync(ClientTest.Timeout, ClientTest.Ct));
        Assert.True(error.Is(RpcErrorCode.ApprovalExpired));
        Assert.Equal("deny", error.Details!.Value.GetProperty("decision").GetString());
    }
}
