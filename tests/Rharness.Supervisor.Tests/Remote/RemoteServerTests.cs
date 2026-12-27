using System.Net.WebSockets;
using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Remote;
using Rharness.Supervisor.Tests.Host;
using Rharness.Supervisor.Tests.Sessions;

namespace Rharness.Supervisor.Tests.Remote;

/// <summary>
/// R0.10a: настоящий сервер на 127.0.0.1 с временным портом и настоящий ClientWebSocket: handshake → список → сессия, начатая
/// у оболочки, видна телефону и её события доходят → сообщение с телефона доходит адаптеру → запрещённый метод METHOD_NOT_FOUND
/// → remote/disable закрывает соединение. HTTP и отказы handshake — RemoteServerTests.Http.cs, два телефона, апрувы и
/// allowStart — RemoteServerTests.Clients.cs.
/// </summary>
public partial class RemoteServerTests
{
    private static readonly CancellationToken Ct = RemoteTestSetup.Ct;

    private static JsonElement Element(string json) => HostTest.Element(json);

    [Fact]
    public async Task Телефон_ВидитСессию_ЕёСобытия_СлаетСообщения_ОтключениеЗакрывает()
    {
        await using var setup = await new RemoteTestSetup().InitializedAsync();
        var enabled = await setup.EnableAsync();
        var phone = await PhoneClient.ConnectAsync(RemoteTestSetup.BaseUri(enabled), Ct);
        await using var _ = phone;

        var hello = await phone.ConnectHandshakenAsync(enabled.Token);
        Assert.Equal((ProtocolInfo.Version, SupervisorInfo.Version, false), (hello.ProtocolVersion, hello.SupervisorVersion, hello.AllowStart));
        await setup.Sessions.WaitUntilAsync(() => setup.Hub.Count == 1, Ct);
        Assert.Equal(1, (await setup.StatusAsync()).ConnectedClients);

        var list = await phone.CallRawAsync(2, Methods.SessionList);
        Assert.Empty(list.Result!.Value.GetProperty("sessions").EnumerateArray());

        // сессия стартует у оболочки (общий роутер) — телефон видит её в списке и её события
        var (adapter, started) = await setup.Sessions.StartAsync("Привет", Ct);
        list = await phone.CallRawAsync(3, Methods.SessionList);
        Assert.Equal(started.SessionId, list.Result!.Value.GetProperty("sessions")[0].GetProperty("sessionId").GetString());
        var user = (UserMessageEvent)await phone.NextEventOfKindAsync("userMessage", Ct);
        Assert.Equal(("Привет", started.SessionId), (user.Text, user.SessionId));

        adapter.Emit(new TextDeltaEvent(started.SessionId, 0, default, "Привет, "));
        Assert.Equal("Привет, ", ((TextDeltaEvent)await phone.NextEventOfKindAsync("textDelta", Ct)).Text);
        adapter.Emit(new TurnEndEvent(started.SessionId, 0, default, 1200, StopReason.EndTurn));
        Assert.Equal(StopReason.EndTurn, ((TurnEndEvent)await phone.NextEventOfKindAsync("turnEnd", Ct)).StopReason);

        // сообщение с телефона → адаптеру; реплика человека — событием перед первым событием хода, который она вызвала
        // (R0.4: насос ставит её перед ходом, поэтому после sendMessage адаптер должен подать хотя бы одно событие)
        var sent = await phone.CallRawAsync(4, Methods.SessionSendMessage, Element($$"""{"sessionId":"{{started.SessionId}}","text":"с телефона"}"""));
        Assert.Null(sent.Error);
        await setup.Sessions.WaitUntilAsync(() => adapter.Messages.Count == 1, Ct);
        Assert.Equal("с телефона", adapter.Messages[0]);
        adapter.Emit(new TextDeltaEvent(started.SessionId, 0, default, "ответ"));
        var reply = (UserMessageEvent)await phone.NextEventAsync(Ct);
        Assert.Equal(("с телефона", started.SessionId), (reply.Text, reply.SessionId));
        Assert.Equal("ответ", ((TextDeltaEvent)await phone.NextEventAsync(Ct)).Text);

        // прочее — METHOD_NOT_FOUND, как будто метода нет; ping — здесь
        var denied = await phone.CallRawAsync(5, Methods.SessionClose, Element($$"""{"sessionId":"{{started.SessionId}}"}"""));
        Assert.Equal((int)RpcErrorCode.MethodNotFound, denied.Error!.Code);
        Assert.Equal(JsonValueKind.Object, (await phone.CallRawAsync(6, RemoteRouter.Ping)).Result!.Value.ValueKind);

        // remote/disable закрывает соединение — корректным Close-кадром (страница видит нормальное закрытие), сервер убирает клиента из реестра
        Assert.Equal(new EmptyResult(), await setup.DisableAsync());
        await phone.Closed.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.Equal(WebSocketCloseStatus.NormalClosure, phone.CloseStatus);
        await setup.Sessions.WaitUntilAsync(() => setup.Hub.Count == 0, Ct);
    }
}
