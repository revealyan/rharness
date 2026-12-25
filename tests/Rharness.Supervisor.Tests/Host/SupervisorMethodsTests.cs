using System.Text.Json.Nodes;
using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Tests.Sessions;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// Реестр по умолчанию: методы-списки — пустой результат правильного типа; методы задач 5–7 — NOT_SUPPORTED
/// с именем метода в data; session/* и approval/respond (задача 8) — связаны с блоком Sessions и отвечают его ошибками.
/// </summary>
public class SupervisorMethodsTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Theory]
    [InlineData(Methods.AccountsList, """{"accounts":[]}""")]
    [InlineData(Methods.HarnessesCatalog, """{"harnesses":[]}""")]
    [InlineData(Methods.HarnessesStatus, """{"harnesses":[]}""")]
    [InlineData(Methods.EnvDetect, """{"tools":[]}""")]
    public async Task МетодыСписки_ПустойРезультатПравилаТипа(string method, string expected)
    {
        var router = HostTest.CreateRouter();
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var response = await router.HandleAsync(RpcMessage.Request(2, method, RpcMessage.EmptyObject), Ct);

        Assert.Null(response!.Error);
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(response.Result!.Value.GetRawText())),
            response.Result.Value.GetRawText());
    }

    [Theory]
    [InlineData(Methods.AccountsDetect)]
    [InlineData(Methods.AccountsValidate)]
    [InlineData(Methods.AccountsLogin)]
    [InlineData(Methods.HarnessesInstall)]
    public async Task НереализованныеМетоды_NotSupported(string method)
    {
        var router = HostTest.CreateRouter();
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var response = await router.HandleAsync(RpcMessage.Request(2, method, RpcMessage.EmptyObject), Ct);

        Assert.Equal((int)RpcErrorCode.NotSupported, response!.Error!.Code);
        var expected = $$"""{"feature":"{{method}}"}""";
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(response.Error.Data!.Value.GetRawText())));
    }

    [Fact]
    public async Task СписокСессий_ПустойБезСессий()
    {
        var router = HostTest.CreateRouter();
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var response = await router.HandleAsync(RpcMessage.Request(2, Methods.SessionList, RpcMessage.EmptyObject), Ct);

        Assert.Null(response!.Error);
        Assert.Empty(response.Result(ProtocolJson.Wire.SessionListResult).Sessions);
    }

    [Theory]
    [InlineData(Methods.SessionSendMessage, """{"sessionId":"s_nope","text":"x"}""")]
    [InlineData(Methods.SessionInterrupt, """{"sessionId":"s_nope"}""")]
    [InlineData(Methods.SessionClose, """{"sessionId":"s_nope"}""")]
    public async Task МетодыСессии_НезнакомаяСессия_SessionNotFound(string method, string parms)
    {
        var router = HostTest.CreateRouter();
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var response = await router.HandleAsync(HostTest.Decode($$"""{"jsonrpc":"2.0","id":2,"method":"{{method}}","params":{{parms}}}"""), Ct);

        Assert.Equal((int)RpcErrorCode.SessionNotFound, response!.Error!.Code);
        Assert.Contains("\"sessionId\":\"s_nope\"", response.Error.Data!.Value.GetRawText());
    }

    [Theory]
    [InlineData("""{"approvalId":"a_1"}""")]
    [InlineData("""{"approvalId":"a_1","decision":0}""")]
    public async Task ApprovalRespond_БезСтрокиDecision_InvalidParams(string parms)
    {
        // STJ прочитал бы отсутствующий enum как allow — проверяем сами
        var router = HostTest.CreateRouter();
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var response = await router.HandleAsync(HostTest.Decode($$"""{"jsonrpc":"2.0","id":2,"method":"approval/respond","params":{{parms}}}"""), Ct);

        Assert.Equal((int)RpcErrorCode.InvalidParams, response!.Error!.Code);
        Assert.Contains("\"field\":\"decision\"", response.Error.Data!.Value.GetRawText());
    }

    [Fact]
    public async Task ApprovalRespond_НезнакомыйАпрув_ApprovalNotFound()
    {
        var router = HostTest.CreateRouter();
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var response = await router.HandleAsync(
            HostTest.Decode("""{"jsonrpc":"2.0","id":2,"method":"approval/respond","params":{"approvalId":"a_1","decision":"allow"}}"""), Ct);

        Assert.Equal((int)RpcErrorCode.ApprovalNotFound, response!.Error!.Code);
    }

    [Theory]
    [InlineData("""{"projectPath":"C:\\x","accountId":"a"}""", "harness")]
    [InlineData("""{"harness":"claude","accountId":"a"}""", "projectPath")]
    [InlineData("""{"harness":"claude","projectPath":"C:\\x"}""", "accountId")]
    public async Task SessionStart_НетОбязательногоПоля_InvalidParams(string parms, string field)
    {
        var router = HostTest.CreateRouter();
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var response = await router.HandleAsync(HostTest.Decode($$"""{"jsonrpc":"2.0","id":2,"method":"session/start","params":{{parms}}}"""), Ct);

        Assert.Equal((int)RpcErrorCode.InvalidParams, response!.Error!.Code);
        Assert.Contains($"\"field\":\"{field}\"", response.Error.Data!.Value.GetRawText());
    }

    [Fact]
    public async Task SessionStart_НезнакомыйХарнес_HarnessUnknown()
    {
        var router = HostTest.CreateRouter();
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var response = await router.HandleAsync(HostTest.Decode(
            """{"jsonrpc":"2.0","id":2,"method":"session/start","params":{"harness":"codex","projectPath":"C:\\x","accountId":"a"}}"""), Ct);

        Assert.Equal((int)RpcErrorCode.HarnessUnknown, response!.Error!.Code);
        Assert.Contains("\"harness\":\"codex\"", response.Error.Data!.Value.GetRawText());
    }
}
