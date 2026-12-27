using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Remote;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Tests.Host;
using Rharness.Supervisor.Tests.Sessions;

namespace Rharness.Supervisor.Tests.Remote;

/// <summary>
/// Блок Remote на фейках (R0.10a): канал сессий — через <see cref="RemoteTap"/> в <see cref="RemoteHub"/> (как в Program.cs),
/// роутер с <c>remote/*</c> — та же проводка (CreateRouter + RemoteControl с ленивым роутером), время — фейк для TTL.
/// Таймаут апрува 10 с: телефон отвечает из теста.
/// </summary>
internal sealed class RemoteTestSetup : IAsyncDisposable
{
    public static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    public FakeTimeProvider Time { get; } = new();

    public RemoteHub Hub { get; } = new();

    public SessionsTestSetup Sessions { get; }

    public ResourcesTestSetup Resources { get; } = new();

    public RemoteControl Remote { get; }

    public MethodRouter Router { get; }

    public RemoteTestSetup()
    {
        Sessions = new SessionsTestSetup(
            new SessionManagerOptions { InitTimeout = TimeSpan.FromSeconds(2), ApprovalTimeoutMs = 10_000, MaxSessions = 4, SilentAfter = TimeSpan.FromSeconds(1) },
            decorateChannel: output => new RemoteTap(output, Hub));
        Remote = new RemoteControl(() => Router ?? throw new InvalidOperationException("роутер не собран"), Hub, Sessions.Outbound, null, Time);
        Router = SupervisorMethods.CreateRouter(Sessions.Manager, Resources.Accounts, Resources.HarnessMethods, Resources.Detector.Detector, null, null, null, null, null, null, null, Remote);
    }

    public async Task<RemoteTestSetup> InitializedAsync()
    {
        await Router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);
        return this;
    }

    public Task<RpcMessage?> CallRawAsync(long id, string method, string parms = "{}") => Router.CallAsync(id, method, parms);

    public async Task<T> CallAsync<T>(long id, string method, JsonTypeInfo<T> type, string parms = "{}") =>
        HostTest.Result<T>((await Router.CallAsync(id, method, parms))!, type);

    public Task<RemoteEnableResult> EnableAsync(int? port = null, bool ttlForever = false, bool allowStart = false)
    {
        var parms = new RemoteEnableParams(port, BindToLan: false, TtlMinutes: ttlForever ? 0 : null, AllowStart: allowStart);
        return CallAsync(1, Methods.RemoteEnable, ProtocolJson.Wire.RemoteEnableResult, JsonSerializer.Serialize(parms, ProtocolJson.Wire.RemoteEnableParams));
    }

    public Task<RemoteStatusResult> StatusAsync() => CallAsync(2, Methods.RemoteStatus, ProtocolJson.Wire.RemoteStatusResult);

    public Task<EmptyResult> DisableAsync() => CallAsync(3, Methods.RemoteDisable, ProtocolJson.Wire.EmptyResult);

    public static Uri BaseUri(RemoteEnableResult enabled) => new($"http://127.0.0.1:{enabled.Port}/");

    public async ValueTask DisposeAsync()
    {
        await Remote.DisposeAsync();
        await Sessions.Manager.DisposeAsync();
    }
}
