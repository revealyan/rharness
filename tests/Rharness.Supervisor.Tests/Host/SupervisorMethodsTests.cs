using System.Text.Json.Nodes;
using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Tests.Sessions;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// Реестр целиком на фейках: методы-списки отвечают правильным типом (accounts/list пуст до detect), обязательные поля
/// методов ресурсов проверяются (-32602), session/* и approval/respond — ошибки блока Sessions. Поведение ресурсов —
/// AccountsMethodsTests, HarnessesMethodsTests, EnvDetectTests.
/// </summary>
public class SupervisorMethodsTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public async Task СписокАккаунтов_ПустойДоДetect()
    {
        var router = HostTest.CreateRouter();
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var response = await router.HandleAsync(RpcMessage.Request(2, Methods.AccountsList, RpcMessage.EmptyObject), Ct);

        Assert.Null(response!.Error);
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse("""{"accounts":[]}"""), JsonNode.Parse(response.Result!.Value.GetRawText())),
            response.Result.Value.GetRawText());
    }

    [Theory]
    [InlineData(Methods.AccountsDetect, "harness")]
    [InlineData(Methods.AccountsValidate, "accountId")]
    [InlineData(Methods.AccountsLogin, "harness")]
    [InlineData(Methods.HarnessesInstall, "harness")]
    [InlineData(Methods.SessionHistory, "sessionId")]
    [InlineData(Methods.SessionRename, "sessionId")]
    public async Task МетодыРесурсов_НетОбязательногоПоля_InvalidParams(string method, string field)
    {
        var router = HostTest.CreateRouter();
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var response = await router.HandleAsync(RpcMessage.Request(2, method, RpcMessage.EmptyObject), Ct);

        Assert.Equal((int)RpcErrorCode.InvalidParams, response!.Error!.Code);
        Assert.Contains($"\"field\":\"{field}\"", response.Error.Data!.Value.GetRawText());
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
    [InlineData(Methods.SessionHistory, """{"sessionId":"s_nope"}""")]
    [InlineData(Methods.SessionHistory, """{"sessionId":"s_nope","afterSeq":500}""")]
    [InlineData(Methods.SessionRename, """{"sessionId":"s_nope","title":"Имя"}""")]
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
            """{"jsonrpc":"2.0","id":2,"method":"session/start","params":{"harness":"gemini","projectPath":"C:\\x","accountId":"a"}}"""), Ct);

        Assert.Equal((int)RpcErrorCode.HarnessUnknown, response!.Error!.Code);
        Assert.Contains("\"harness\":\"gemini\"", response.Error.Data!.Value.GetRawText());
    }
}
