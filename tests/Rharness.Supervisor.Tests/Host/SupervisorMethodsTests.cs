using System.Text.Json.Nodes;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>Реестр по умолчанию: методы-списки — пустой результат правильного типа, остальные — NOT_SUPPORTED с именем метода в data.</summary>
public class SupervisorMethodsTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Theory]
    [InlineData(Methods.SessionList, """{"sessions":[]}""")]
    [InlineData(Methods.AccountsList, """{"accounts":[]}""")]
    [InlineData(Methods.HarnessesCatalog, """{"harnesses":[]}""")]
    [InlineData(Methods.HarnessesStatus, """{"harnesses":[]}""")]
    [InlineData(Methods.EnvDetect, """{"tools":[]}""")]
    public async Task МетодыСписки_ПустойРезультатПравилаТипа(string method, string expected)
    {
        var router = SupervisorMethods.CreateRouter();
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
    [InlineData(Methods.SessionStart)]
    [InlineData(Methods.SessionSendMessage)]
    [InlineData(Methods.SessionInterrupt)]
    [InlineData(Methods.SessionClose)]
    [InlineData(Methods.ApprovalRespond)]
    public async Task НереализованныеМетоды_NotSupported(string method)
    {
        var router = SupervisorMethods.CreateRouter();
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var response = await router.HandleAsync(RpcMessage.Request(2, method, RpcMessage.EmptyObject), Ct);

        Assert.Equal((int)RpcErrorCode.NotSupported, response!.Error!.Code);
        var expected = $$"""{"feature":"{{method}}"}""";
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(response.Error.Data!.Value.GetRawText())));
    }
}
