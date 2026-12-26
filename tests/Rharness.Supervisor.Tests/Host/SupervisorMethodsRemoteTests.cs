using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Tests.Remote;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>R0.10a: регистрация <c>remote/*</c> — без блока заглушки NOT_SUPPORTED (как files/git/mcp), с блоком настоящие обработчики; capability <c>remote.control</c> в handshake.</summary>
public class SupervisorMethodsRemoteTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task БезБлока_ВсеМетоды_NotSupported()
    {
        var router = await new ResourcesTestSetup().InitializedRouterAsync();
        Assert.Equal(4, SupervisorMethods.RemoteMethodNames.Length);
        foreach (var method in SupervisorMethods.RemoteMethodNames)
        {
            var response = await router.CallAsync(2, method);
            Assert.Equal((int)RpcErrorCode.NotSupported, response!.Error!.Code);
            Assert.Equal(method, response.Error.Data!.Value.GetProperty("feature").GetString());
        }
    }

    [Fact]
    public async Task СБлоком_StatusИDisableРаботают_CapabilityВHandshake()
    {
        await using var setup = await new RemoteTestSetup().InitializedAsync();
        var status = await setup.CallRawAsync(2, Methods.RemoteStatus);
        Assert.False(status!.Result!.Value.GetProperty("enabled").GetBoolean());
        Assert.Equal(new EmptyResult(), HostTest.Result<EmptyResult>((await setup.CallRawAsync(3, Methods.RemoteDisable))!, ProtocolJson.Wire.EmptyResult));

        Assert.Contains("remote.control", SupervisorInfo.Handshake().Capabilities);
    }
}
