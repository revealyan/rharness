using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Живые события, пришедшие во время загрузки истории: копятся и применяются после; повторы по seq пропускаются.</summary>
public partial class ShellViewModelTests
{
    [Fact]
    public async Task ЖивоеСобытиеВоВремяЗагрузкиИстории_КопитсяПрименяетсяПослеПовторыПропускаются()
    {
        RpcMessage? held = null;
        await using var supervisor = PastSupervisor(history: request =>
        {
            held = request;
            return null; // история «едет»: ответ пошлём сами
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var session = shell.Open(Row(shell, "s_old"));

        supervisor.Event("s_old", 2, "textDelta", """{"text":"дубль истории"}"""); // уже есть в истории
        supervisor.Event("s_old", 6, "textDelta", """{"text":"после истории"}"""); // живое, новее
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.Empty(session.Transcript); // копятся, пока история грузится

        supervisor.Reply(held!, RpcMessage.Success(held!.Id!.Value, PresentationTest.Element(HistoryPage("s_old", "null", Page1))));
        await PresentationTest.UntilAsync(() => session.HistoryLoaded);

        Assert.Equal("Сначала посмотрю референсыпосле истории", ((AssistantTextItem)session.Transcript[0]).Text); // дубль seq 2 пропущен
    }
}
