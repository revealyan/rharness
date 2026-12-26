using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>
/// R0.4: <c>SessionsApi.SendMessageAsync</c> с вложениями (features 1.17) — данные base64 уходят в <c>attachments</c>;
/// уведомление <c>session/userMessageReturned</c> (features 1.18) поднимается событием <see cref="SupervisorClient.UserMessageReturned"/>.
/// </summary>
public class InputApiTests
{
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=";

    [Fact]
    public async Task SendMessage_СВложениями_ПараметрыНаПроводе_БезВложенийПолеНеПишется()
    {
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.SessionSendMessage, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject)));
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        await client.Sessions.SendMessageAsync("s_1", "Что на картинке?",
            [new Attachment("shot.png", "image/png", 68, Png, "docs/shot.png"), new Attachment("notes.txt", "text/plain", 12, "0J/RgNC40LLQtdGCLAo=")], ClientTest.Ct);
        await client.Sessions.SendMessageAsync("s_1", "Просто текст", ct: ClientTest.Ct);

        var sent = supervisor.Requests.Where(r => r.Method == Methods.SessionSendMessage).ToList();
        Assert.True(ClientTest.SameJson(ClientTest.Element(
            $$"""{"sessionId":"s_1","text":"Что на картинке?","attachments":[{"name":"shot.png","mime":"image/png","sizeBytes":68,"dataBase64":"{{Png}}","path":"docs/shot.png"},{"name":"notes.txt","mime":"text/plain","sizeBytes":12,"dataBase64":"0J/RgNC40LLQtdGCLAo="}]}"""),
            ClientTest.Params(sent[0])), ClientTest.Params(sent[0]).GetRawText());
        Assert.True(ClientTest.SameJson(ClientTest.Element("""{"sessionId":"s_1","text":"Просто текст"}"""), ClientTest.Params(sent[1])), ClientTest.Params(sent[1]).GetRawText());
    }

    [Fact]
    public async Task UserMessageReturned_УведомлениеСобытием_ТекстИВложения()
    {
        await using var supervisor = new FakeSupervisor();
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);
        var returned = new TaskCompletionSource<UserMessageReturnedNotification>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.UserMessageReturned += n => returned.TrySetResult(n);

        supervisor.Notify(Methods.SessionUserMessageReturned,
            """{"sessionId":"s_1","text":"Опиши","attachments":[{"name":"shot.png","mime":"image/png","sizeBytes":68}]}""");
        var received = await returned.Task.WaitAsync(ClientTest.Timeout, ClientTest.Ct);

        Assert.Equal(("s_1", "Опиши", "shot.png", 68L), (received.SessionId, received.Text, received.Attachments![0].Name, received.Attachments[0].SizeBytes));
        Assert.Null(received.Attachments[0].Path);
    }

    [Fact]
    public async Task UserMessageReturned_НеПопадаетВПотокСобытийСессии()
    {
        var transport = new InMemoryTransport();
        await using var connection = new RpcConnection(transport);
        connection.Start();
        var events = new List<SessionEvent>();
        var unknown = new List<RpcMessage>();
        var returned = new List<UserMessageReturnedNotification>();
        connection.SessionEventReceived += events.Add;
        connection.UnknownNotification += unknown.Add;
        connection.UserMessageReturned += returned.Add;

        transport.Send(ClientTest.Notify(Methods.SessionUserMessageReturned, """{"sessionId":"s_1","text":"Опиши"}"""));
        await ClientTest.BarrierAsync(connection, transport);

        Assert.Equal("Опиши", Assert.Single(returned).Text);
        Assert.Empty(events);
        Assert.Empty(unknown);
    }
}
