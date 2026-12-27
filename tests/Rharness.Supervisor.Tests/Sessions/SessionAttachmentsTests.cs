using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Tests.Host;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>
/// R0.4: вложения (features 1.17) — <c>sendMessage</c> и <c>session/start</c> с вложениями: реплика в канале и в базе несёт
/// только сведения (имя, mime, размер — без данных), адаптер получает данные; лимиты канала и неподдерживаемое харнесом → -32602.
/// </summary>
public class SessionAttachmentsTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private const string PngBase64 = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=";

    private static Attachment Png() => new("shot.png", "image/png", 999, PngBase64, "docs/shot.png");

    [Fact]
    public async Task SendMessage_СВложениями_АдаптеруДанные_КаналТолькоСведения()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(ct: Ct);
        await setup.WaitForEventsAsync(1, Ct);

        await setup.Manager.SendMessageAsync(new(result.SessionId, "Что на картинке?", [Png()]), Ct);
        adapter.Emit(new TextDeltaEvent(result.SessionId, 0, default, "Квадрат"));
        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 5, StopReason.EndTurn));
        var events = await setup.WaitForEventsAsync(4, Ct);

        var message = Assert.IsType<UserMessageEvent>(events[1]);
        Assert.Equal(("Что на картинке?", "shot.png", "image/png", 999L), (message.Text, message.Attachments![0].Name, message.Attachments[0].Mime, message.Attachments[0].SizeBytes));
        Assert.Equal(PngBase64, adapter.Inputs.Single().Attachments!.Single().DataBase64); // данные — харнесу
        var wire = setup.Frames().Single(f => f.Method == Methods.SessionEvent && f.Params!.Value.GetRawText().Contains("\"userMessage\"", StringComparison.Ordinal)).Params!.Value.GetRawText();
        Assert.Contains("\"attachments\":[{\"name\":\"shot.png\",\"mime\":\"image/png\",\"sizeBytes\":999,\"path\":\"docs/shot.png\"}]", wire, StringComparison.Ordinal);
        Assert.DoesNotContain("dataBase64", wire, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendMessage_ВложениеБольше10МБ_TooLarge_АдаптеруНичего()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(ct: Ct);

        var big = new Attachment("big.png", "image/png", 1, new string('A', 13981016));
        var error = await SessionAssert.ErrorOf(setup.Manager.SendMessageAsync(new(result.SessionId, "x", [big]), Ct));

        Assert.Equal((int)RpcErrorCode.InvalidParams, error.Code);
        Assert.Contains("\"field\":\"attachments\",\"reason\":\"tooLarge\"", error.Data!.Value.GetRawText(), StringComparison.Ordinal);
        Assert.Empty(adapter.Messages);
        Assert.Equal(SessionPhase.Idle, setup.Manager.List()[0].Phase);
    }

    [Fact]
    public async Task SendMessage_БинарноеВложение_UnsupportedAttachment_СИменем()
    {
        var setup = new SessionsTestSetup(adapterFactory: () => new FakeHarnessAdapter { RejectAttachments = true });
        var (adapter, result) = await setup.StartAsync(ct: Ct);

        var error = await SessionAssert.ErrorOf(setup.Manager.SendMessageAsync(new(result.SessionId, "x", [new Attachment("doc.pdf", "application/pdf", 8, "JVBERi0xLjQK")]), Ct));

        Assert.Equal((int)RpcErrorCode.InvalidParams, error.Code);
        Assert.Contains("\"field\":\"attachments\",\"reason\":\"unsupportedAttachment\",\"name\":\"doc.pdf\"", error.Data!.Value.GetRawText(), StringComparison.Ordinal);
        Assert.Empty(adapter.Messages);
    }

    [Fact]
    public async Task SendMessage_БезДанныхИлиБезИмени_InvalidИMissingData_ТолькоВложениеБезТекста_Уходит()
    {
        var setup = new SessionsTestSetup();
        var (adapter, result) = await setup.StartAsync(ct: Ct);

        var noData = await SessionAssert.ErrorOf(setup.Manager.SendMessageAsync(new(result.SessionId, "x", [new Attachment("a.txt", "text/plain", 1)]), Ct));
        Assert.Contains("\"reason\":\"missingData\"", noData.Data!.Value.GetRawText(), StringComparison.Ordinal);
        var badName = await SessionAssert.ErrorOf(setup.Manager.SendMessageAsync(new(result.SessionId, "x", [new Attachment("", "text/plain", 1, "YQ==")]), Ct));
        Assert.Contains("\"reason\":\"invalid\"", badName.Data!.Value.GetRawText(), StringComparison.Ordinal);
        var noText = await SessionAssert.ErrorOf(setup.Manager.SendMessageAsync(new(result.SessionId, "", null), Ct));
        Assert.Contains("\"field\":\"text\",\"reason\":\"missing\"", noText.Data!.Value.GetRawText(), StringComparison.Ordinal);

        await setup.Manager.SendMessageAsync(new(result.SessionId, "", [Png()]), Ct); // картинка без подписи — ход
        Assert.Equal(string.Empty, adapter.Messages.Single());
        Assert.Single(adapter.Inputs.Single().Attachments!);
        // реплика уходит в канал перед первым событием хода (насос) — харнес должен подать это событие
        adapter.Emit(new TextDeltaEvent(result.SessionId, 0, default, "Квадрат"));
        var events = await setup.WaitForEventsAsync(3, Ct); // processState + userMessage + textDelta
        Assert.Equal("shot.png", events.OfType<UserMessageEvent>().Single().Attachments!.Single().Name);
    }

    [Fact]
    public async Task Start_СПромптомИВложениями_СпекаНесётВложения_РепликаСВложениями()
    {
        var setup = new SessionsTestSetup();
        var start = setup.Manager.StartAsync(setup.StartParams("Опиши") with { Attachments = [Png()] }, Ct);
        var adapter = await setup.Created.Reader.ReadAsync(Ct);
        adapter.Initialize();
        var started = await start;

        Assert.Equal(("Опиши", "shot.png"), (adapter.Spec!.Prompt, adapter.Spec.PromptAttachments!.Single().Name));
        var events = await setup.WaitForEventsAsync(2, Ct); // userMessage + processState
        Assert.Equal(("Опиши", 1), (events.OfType<UserMessageEvent>().Single().Text, events.OfType<UserMessageEvent>().Single().Attachments!.Length));
        Assert.Equal(SessionPhase.Running, setup.Manager.List()[0].Phase);
        Assert.Equal(started.SessionId, adapter.Spec.SessionId);
    }

    [Fact]
    public async Task Start_СВложениямиБезТекста_ТожеХод_РепликаБезТекста()
    {
        var setup = new SessionsTestSetup();
        var parms = setup.StartParams() with { Prompt = null, Attachments = [Png()] };
        var start = setup.Manager.StartAsync(parms, Ct);
        var adapter = await setup.Created.Reader.ReadAsync(Ct);
        adapter.Initialize();

        await start;

        Assert.Equal(string.Empty, adapter.Spec!.Prompt);
        Assert.Single(adapter.Spec.PromptAttachments!);
        var events = await setup.WaitForEventsAsync(2, Ct);
        var message = events.OfType<UserMessageEvent>().Single();
        Assert.Equal(("", "shot.png"), (message.Text, message.Attachments![0].Name));
        Assert.Equal(SessionPhase.Running, setup.Manager.List()[0].Phase);
    }

    [Fact]
    public async Task Start_СлишкомБольшоеВложение_TooLarge_ДоЗапуска()
    {
        var setup = new SessionsTestSetup();
        var parms = setup.StartParams("Опиши") with { Attachments = [new Attachment("big.png", "image/png", 1, new string('A', 13981016))] };

        var error = await SessionAssert.ErrorOf(setup.Manager.StartAsync(parms, Ct));

        Assert.Contains("\"reason\":\"tooLarge\"", error.Data!.Value.GetRawText(), StringComparison.Ordinal);
        Assert.False(setup.Created.Reader.TryRead(out _), "процесс харнеса не должен запускаться");
    }
}
