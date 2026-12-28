using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Tests.Host;
using Rharness.Supervisor.Tests.Sessions;

namespace Rharness.Supervisor.Tests.Remote;

/// <summary>R0.10a: несколько телефонов получают одни события; revoke по id закрывает только его; approval/request доходит телефону, ответ с телефона — адаптеру; session/start с телефона только при allowStart.</summary>
public partial class RemoteServerTests
{
    [Fact]
    public async Task ДваТелефона_ОбаПолучаютСобытия_RevokeОдногоЗакрываетТолькоЕго()
    {
        await using var setup = await new RemoteTestSetup().InitializedAsync();
        var enabled = await setup.EnableAsync();
        var baseUri = RemoteTestSetup.BaseUri(enabled);
        var first = await PhoneClient.ConnectAsync(baseUri, Ct);
        var second = await PhoneClient.ConnectAsync(baseUri, Ct);
        await using var _ = first;
        await using var __ = second;
        var hello1 = await first.ConnectHandshakenAsync(enabled.Token);
        var hello2 = await second.ConnectHandshakenAsync(enabled.Token);
        Assert.NotEqual(hello1.ClientId, hello2.ClientId);
        await setup.Sessions.WaitUntilAsync(() => setup.Hub.Count == 2, Ct);
        var status = await setup.StatusAsync();
        Assert.Equal(2, status.ConnectedClients);
        // R0.10b: подключённые списком — id для revoke, имя из handshake
        Assert.Equal(new[] { hello1.ClientId, hello2.ClientId }.OrderBy(id => id, StringComparer.Ordinal).ToArray(), status.Clients!.Select(client => client.ClientId).OrderBy(id => id, StringComparer.Ordinal).ToArray()); // id случайные — сравниваем оба списка отсортированными
        Assert.All(status.Clients!, client => Assert.Equal("phone", client.Name));
        Assert.All(status.Clients!, client => Assert.True(client.ConnectedAt <= DateTime.UtcNow));

        var (adapter, started) = await setup.Sessions.StartAsync(ct: Ct);
        adapter.Emit(new TextDeltaEvent(started.SessionId, 0, default, "всем"));
        Assert.Equal("всем", ((TextDeltaEvent)await first.NextEventOfKindAsync("textDelta", Ct)).Text);
        Assert.Equal("всем", ((TextDeltaEvent)await second.NextEventOfKindAsync("textDelta", Ct)).Text);

        var revoked = await setup.Router.CallAsync(5, Methods.RemoteRevoke, $$"""{"clientId":"{{hello1.ClientId}}"}""");
        Assert.Null(revoked!.Error);
        await first.Closed.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.Equal(System.Net.WebSockets.WebSocketCloseStatus.NormalClosure, first.CloseStatus); // revoke — тоже корректный Close
        await setup.Sessions.WaitUntilAsync(() => setup.Hub.Count == 1, Ct);
        Assert.Equal(hello2.ClientId, Assert.Single(setup.Hub.Clients).ClientId);
        Assert.Equal(enabled.Token, (await setup.StatusAsync()).Token); // токен при revoke по id жив
        Assert.Equal(hello2.ClientId, Assert.Single((await setup.StatusAsync()).Clients!).ClientId);

        adapter.Emit(new TextDeltaEvent(started.SessionId, 0, default, "второму"));
        Assert.Equal("второму", ((TextDeltaEvent)await second.NextEventOfKindAsync("textDelta", Ct)).Text);
        Assert.Equal((int)RpcErrorCode.InvalidParams, (await setup.Router.CallAsync(6, Methods.RemoteRevoke, $$"""{"clientId":"{{hello1.ClientId}}"}"""))!.Error!.Code);
    }

    [Fact]
    public async Task ApprovalRequest_Дошёл_ОтветСТелефона_КХарнесу_Опоздание_Ошибка()
    {
        await using var setup = await new RemoteTestSetup().InitializedAsync();
        var enabled = await setup.EnableAsync();
        var phone = await PhoneClient.ConnectAsync(RemoteTestSetup.BaseUri(enabled), Ct);
        await using var _ = phone;
        await phone.ConnectHandshakenAsync(enabled.Token);
        await setup.Sessions.WaitUntilAsync(() => setup.Hub.Count == 1, Ct);
        var (adapter, started) = await setup.Sessions.StartAsync(ct: Ct);

        adapter.Emit(SessionsTestSetup.Approval(started.SessionId, "a_1", "Bash", ApprovalStatus.Pending));
        var pending = await phone.NextEventOfKindAsync("approval", Ct);
        Assert.Equal(ApprovalStatus.Pending, ((ApprovalEvent)pending).Status);
        var request = await phone.NextPushOfMethodAsync(Methods.ApprovalRequest, Ct);
        Assert.Equal("a_1", request.Params!.Value.GetProperty("approvalId").GetString());
        Assert.NotNull(request.Id);

        // подтверждение «карточку видели» и решение — как страница телефона
        await phone.SendAsync(RpcMessage.Success(request.Id!.Value, RpcMessage.NullValue), Ct);
        var respond = await phone.CallRawAsync(2, Methods.ApprovalRespond, Element("""{"approvalId":"a_1","decision":"allowForSession"}"""));
        Assert.Null(respond.Error);
        await setup.Sessions.WaitUntilAsync(() => adapter.Responses.Count == 1, Ct);
        Assert.Equal(("a_1", ApprovalDecision.AllowForSession), adapter.Responses[0]);
        var resolved = (ApprovalEvent)await phone.NextEventOfKindAsync("approval", Ct);
        Assert.Equal((ApprovalStatus.Resolved, ApprovalDecision.AllowForSession), (resolved.Status, resolved.Decision));

        var late = await phone.CallRawAsync(3, Methods.ApprovalRespond, Element("""{"approvalId":"a_1","decision":"deny"}"""));
        Assert.Equal((int)RpcErrorCode.ApprovalNotFound, late.Error!.Code);
        var noDecision = await phone.CallRawAsync(4, Methods.ApprovalRespond, Element("""{"approvalId":"a_2"}"""));
        Assert.Equal((int)RpcErrorCode.InvalidParams, noDecision.Error!.Code); // decision обязателен — проверка общего роутера
    }

    [Fact]
    public async Task Очередь_ПрерываниеСТелефона_ВозвратРеплики_ДошёлТелефону()
    {
        await using var setup = await new RemoteTestSetup().InitializedAsync();
        var enabled = await setup.EnableAsync();
        var phone = await PhoneClient.ConnectAsync(RemoteTestSetup.BaseUri(enabled), Ct);
        await using var _ = phone;
        await phone.ConnectHandshakenAsync(enabled.Token);
        await setup.Sessions.WaitUntilAsync(() => setup.Hub.Count == 1, Ct);
        var (adapter, started) = await setup.Sessions.StartAsync("ход", Ct); // ход идёт

        // сообщение с телефона во время хода — в очередь отправки (R0.4), харнес его ещё не получил
        var sent = await phone.CallRawAsync(2, Methods.SessionSendMessage, Element($$"""{"sessionId":"{{started.SessionId}}","text":"в очереди"}"""));
        Assert.Null(sent.Error);
        Assert.Empty(adapter.Messages);
        var stop = await phone.CallRawAsync(3, Methods.SessionInterrupt, Element($$"""{"sessionId":"{{started.SessionId}}"}"""));
        Assert.Null(stop.Error);
        adapter.Emit(new TurnEndEvent(started.SessionId, 0, default, 10, StopReason.Interrupted));

        // реплика вернулась в инпут оболочки — уведомление ответвляется и телефону, чтобы снять свой «pending» пузырёк
        var returned = await phone.NextPushOfMethodAsync(Methods.SessionUserMessageReturned, Ct);
        Assert.Equal(("в очереди", started.SessionId), (returned.Params!.Value.GetProperty("text").GetString(), returned.Params.Value.GetProperty("sessionId").GetString()));
        Assert.Equal(StopReason.Interrupted, ((TurnEndEvent)await phone.NextEventOfKindAsync("turnEnd", Ct)).StopReason);
        Assert.Empty(adapter.Messages);
    }

    [Fact]
    public async Task SessionStart_СТелефона_ТолькоПриAllowStart()
    {
        await using var setup = await new RemoteTestSetup().InitializedAsync();
        var enabled = await setup.EnableAsync(allowStart: true);
        var phone = await PhoneClient.ConnectAsync(RemoteTestSetup.BaseUri(enabled), Ct);
        await using var _ = phone;
        var hello = await phone.ConnectHandshakenAsync(enabled.Token);
        Assert.True(hello.AllowStart);
        await setup.Sessions.WaitUntilAsync(() => setup.Hub.Count == 1, Ct);

        var parms = Element($$"""{"harness":"claude","projectPath":"C:\\work\\app","accountId":"{{SessionsTestSetup.OAuthAccountId}}","prompt":"с телефона"}""");
        var start = phone.CallRawAsync(2, Methods.SessionStart, parms);
        var adapter = await setup.Sessions.Created.Reader.ReadAsync(Ct);
        adapter.Initialize();
        var result = await start;
        Assert.Null(result.Error);
        var sessionId = result.Result!.Value.Deserialize(ProtocolJson.Wire.SessionStartResult)!.SessionId;
        Assert.Equal("с телефона", ((UserMessageEvent)await phone.NextEventOfKindAsync("userMessage", Ct)).Text);
        Assert.NotNull(sessionId);

        // без allowStart — метод «не существует»
        await setup.DisableAsync();
        var strict = await setup.EnableAsync();
        await phone.Closed.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        var second = await PhoneClient.ConnectAsync(RemoteTestSetup.BaseUri(strict), Ct);
        await using var __ = second;
        await second.ConnectHandshakenAsync(strict.Token);
        Assert.Equal((int)RpcErrorCode.MethodNotFound, (await second.CallRawAsync(3, Methods.SessionStart, parms)).Error!.Code);
    }
}
