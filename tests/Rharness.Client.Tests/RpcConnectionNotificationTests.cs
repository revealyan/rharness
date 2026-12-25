using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>Уведомления супервизора → события клиента: события сессий (union по kind), прогресс, логин, неизвестные, битые строки.</summary>
public class RpcConnectionNotificationTests
{
    private const string TextDelta =
        """{"kind":"textDelta","sessionId":"s_1","seq":12,"at":"2026-12-21T14:00:00.123Z","text":"Привет, "}""";

    private const string ToolStart =
        """{"kind":"toolStart","sessionId":"s_2","seq":13,"at":"2026-12-21T14:00:01.000Z","toolCallId":"tc_1","name":"Read","input":{"file_path":"C:\\work\\app\\Program.cs"}}""";

    [Fact]
    public async Task SessionEvent_ЧитаетсяКакUnionПоКind_ПорядокСохранён()
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport);
        connection.Start();
        var events = new List<SessionEvent>();
        connection.SessionEventReceived += events.Add;

        transport.Send(ClientTest.Notify("session/event", TextDelta));
        transport.Send(ClientTest.Notify("session/event", ToolStart));
        await ClientTest.BarrierAsync(connection, transport);

        Assert.Equal(2, events.Count);
        var text = Assert.IsType<TextDeltaEvent>(events[0]);
        Assert.Equal("s_1", text.SessionId);
        Assert.Equal(12, text.Seq);
        Assert.Equal("Привет, ", text.Text);
        var tool = Assert.IsType<ToolStartEvent>(events[1]);
        Assert.Equal("tc_1", tool.ToolCallId);
        Assert.Equal("C:\\work\\app\\Program.cs", tool.Input.GetProperty("file_path").GetString());
    }

    [Fact]
    public async Task ПрогрессИЛогин_СвоиСобытия()
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport);
        connection.Start();
        InstallProgressNotification? progress = null;
        LoginFinishedNotification? login = null;
        connection.InstallProgress += p => progress = p;
        connection.LoginFinished += l => login = l;

        transport.Send(ClientTest.Notify("harnesses/installProgress",
            """{"harness":"claude","phase":"download","receivedBytes":1024,"totalBytes":4096,"message":"зеркало"}"""));
        transport.Send(ClientTest.Notify("accounts/loginFinished",
            """{"loginId":"l_1","harness":"claude","outcome":"loggedIn","accountId":"claude:oauth"}"""));
        await ClientTest.BarrierAsync(connection, transport);

        Assert.Equal(InstallPhase.Download, progress?.Phase);
        Assert.Equal(1024, progress?.ReceivedBytes);
        Assert.Equal("зеркало", progress?.Message);
        Assert.Equal(LoginOutcome.LoggedIn, login?.Outcome);
        Assert.Equal("claude:oauth", login?.AccountId);
    }

    [Fact]
    public async Task НеизвестноеУведомлениеИНезнакомыйKind_ВUnknownNotification()
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport);
        connection.Start();
        var unknown = new List<RpcMessage>();
        var events = new List<SessionEvent>();
        connection.UnknownNotification += unknown.Add;
        connection.SessionEventReceived += events.Add;

        transport.Send(ClientTest.Notify("foo/bar", """{"x":1}"""));
        transport.Send(ClientTest.Notify("session/event",
            """{"kind":"teleport","sessionId":"s_1","seq":1,"at":"2026-12-21T14:00:00.000Z"}"""));
        await ClientTest.BarrierAsync(connection, transport);

        Assert.Empty(events);
        Assert.Equal(["foo/bar", "session/event"], unknown.Select(m => m.Method!));
    }

    [Fact]
    public async Task БитаяСтрока_СобытиеInvalidFrame_КаналЖив()
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport);
        connection.Start();
        var invalid = new List<string>();
        connection.InvalidFrame += invalid.Add;

        transport.Send("это не json");
        transport.Send("[1,2,3]");
        transport.Send("");
        await ClientTest.BarrierAsync(connection, transport);

        Assert.Equal(["это не json", "[1,2,3]"], invalid);
    }

    [Fact]
    public async Task ИсключениеОбработчика_НеРвётКанал_УходитВHandlerFailed()
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport);
        connection.Start();
        var second = new List<SessionEvent>();
        var failures = new List<Exception>();
        connection.SessionEventReceived += _ => throw new InvalidOperationException("_ui_");
        connection.SessionEventReceived += second.Add;
        connection.HandlerFailed += failures.Add;

        transport.Send(ClientTest.Notify("session/event", TextDelta));
        await ClientTest.BarrierAsync(connection, transport);

        Assert.Equal("_ui_", Assert.Single(failures).Message);
        Assert.IsType<TextDeltaEvent>(Assert.Single(second)); // упавший подписчик не лишил второго события
    }
}
