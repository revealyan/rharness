using System.Text.Json.Serialization.Metadata;
using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>
/// R0.5c: <c>session/handoff</c> (<see cref="SessionsApi.HandoffAsync"/>) — params <c>{sessionId, targetHarness?}</c> (null не пишется),
/// результат — <see cref="SessionStartResult"/> новой сессии; уведомление <c>session/renamed</c> поднимается событием
/// <see cref="SupervisorClient.SessionRenamed"/> (ai / manual) и не попадает в поток <c>session/event</c> и в неизвестные.
/// </summary>
public class SessionsHandoffTests
{
    private const string Started =
        """{"sessionId":"s_2","model":"m","cwd":"C:\\work\\app","permissionMode":"default","capabilities":["resume"]}""";

    [Fact]
    public async Task Handoff_ПараметрыНаПроводе_РезультатНовойСессии()
    {
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.SessionHandoff, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(Started))));
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var result = await client.Sessions.HandoffAsync("s_1", ct: ClientTest.Ct);
        Assert.Equal(("s_2", "m", "C:\\work\\app"), (result.SessionId, result.Model, result.Cwd));
        Assert.True(ClientTest.SameJson(ClientTest.Element("""{"sessionId":"s_1"}"""), ClientTest.Params(supervisor.Request(Methods.SessionHandoff))), // null-поля не пишутся
            ClientTest.Params(supervisor.Request(Methods.SessionHandoff)).GetRawText());

        await client.Sessions.HandoffAsync("s_1", "claude", ClientTest.Ct);
        Assert.Contains("\"targetHarness\":\"claude\"", supervisor.Requests.Last().Params!.Value.GetRawText());
    }

    [Fact]
    public async Task Handoff_ОшибкаПрикрепляетсяNotSupported()
    {
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.SessionHandoff, r => RpcMessage.Failure(r.Id!.Value,
            new RpcError((int)RpcErrorCode.NotSupported, "handoff:codex", ClientTest.Element("""{"feature":"handoff:codex"}""")))));
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var error = await Assert.ThrowsAsync<RpcException>(() => client.Sessions.HandoffAsync("s_1", "codex", ClientTest.Ct));
        Assert.Equal((int)RpcErrorCode.NotSupported, error.Code);
        Assert.Contains("handoff:codex", error.Details!.Value.GetRawText());
    }

    [Theory]
    [InlineData("ai")]
    [InlineData("manual")]
    public async Task Renamed_УведомлениеСобытием_Источник_НеВПотокСобытий(string source)
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport);
        connection.Start();
        var events = new List<SessionEvent>();
        var unknown = new List<RpcMessage>();
        var renamed = new List<SessionRenamedNotification>();
        connection.SessionEventReceived += events.Add;
        connection.UnknownNotification += unknown.Add;
        connection.SessionRenamed += renamed.Add;

        transport.Send(ClientTest.Notify(Methods.SessionRenamed, $$"""{"sessionId":"s_1","title":"План фриланса","source":"{{source}}"}"""));
        await ClientTest.BarrierAsync(connection, transport);

        var received = Assert.Single(renamed);
        Assert.Equal(("s_1", "План фриланса"), (received.SessionId, received.Title));
        Assert.Equal(source == "ai" ? SessionTitleSource.Ai : SessionTitleSource.Manual, received.Source);
        Assert.Empty(events);
        Assert.Empty(unknown);
    }

    [Fact]
    public async Task Renamed_ЧерезSupervisorClient_НезнакомыйИсточникНеРвётКанал()
    {
        await using var supervisor = new FakeSupervisor();
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);
        var renamed = new TaskCompletionSource<SessionRenamedNotification>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.SessionRenamed += n => renamed.TrySetResult(n);
        var unknown = new List<RpcMessage>();
        client.UnknownNotification += unknown.Add;

        supervisor.Notify(Methods.SessionRenamed, """{"sessionId":"s_1","title":"Имя","source":"ai"}""");
        var received = await renamed.Task.WaitAsync(ClientTest.Timeout, ClientTest.Ct);
        Assert.Equal(SessionTitleSource.Ai, received.Source);

        supervisor.Notify(Methods.SessionRenamed, """{"sessionId":"s_1","title":"Имя","source":"tomorrow"}"""); // минорное расширение
        await ClientTest.BarrierAsync(client); // канал жив (ответ на ping дошёл) — незнакомое значение не рвёт чтение
        Assert.Single(unknown); // сырьём в неизвестные — как незнакомый kind события
    }
}
