using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Mcp;

/// <summary>Общая проверка ошибок реестров: вызов бросает <see cref="RpcException"/> с кодом и полями <c>data</c> (reason/field/kind).</summary>
internal static class RegistryAssert
{
    public static async Task ErrorAsync(Func<Task> call, RpcErrorCode code, string? reason = null, string? field = null, string? kind = null, string? detailContains = null)
    {
        var error = await Assert.ThrowsAsync<RpcException>(call);
        Assert.Equal((int)code, error.Error.Code);
        var data = error.Error.Data!.Value.GetRawText();
        if (reason is not null)
        {
            Assert.Contains($"\"reason\":\"{reason}\"", data);
        }

        if (field is not null)
        {
            Assert.Contains($"\"field\":\"{field}\"", data);
        }

        if (kind is not null)
        {
            Assert.Contains($"\"kind\":\"{kind}\"", data);
        }

        if (detailContains is not null)
        {
            Assert.Contains(detailContains, data);
        }
    }
}
