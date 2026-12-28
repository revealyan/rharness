using Rharness.Presentation.Session.Browser;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Плитки портов из <c>ports/list</c>, домашняя страница с плитками, активация панели — движку «скрыто».</summary>
public sealed partial class BrowserViewModelTests
{
    [Fact]
    public void Порты_TcpБезПовторовПоВозрастанию_СсылкиLocalhost()
    {
        var links = BrowserViewModel.LinksOf(
        [
            new PortInfo(PortProtocol.Udp, "::", 5353, 1, "s", "bash.exe"),
            new PortInfo(PortProtocol.Tcp, "0.0.0.0", 3000, 2, "s", "C:\\nodejs\\node.exe"),
            new PortInfo(PortProtocol.Tcp, "127.0.0.1", 3000, 3, "s", "node.exe"),
            new PortInfo(PortProtocol.Tcp, "::", 18765, 4, "s", null),
        ]);
        Assert.Equal([("node.exe", "http://localhost:3000", "3000 · node.exe"), ("порт", "http://localhost:18765", "18765 · порт")],
            links.Select(link => (link.Title, link.Url, link.Detail)).ToArray());
        var html = BrowserHome.Html(links);
        Assert.Contains("<title>rharness</title>", html);
        Assert.Contains("href=\"http://localhost:3000\"", html);
        Assert.Contains("Логины и куки сохраняются", html);
        Assert.Contains("Пока нет локальных портов", BrowserHome.Html([]));
    }

    [Fact]
    public async Task Активация_ПортыСессии_Плитки_Скрытие_ДвижкуНевидимо()
    {
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.PortsList,
            """{"ports":[{"protocol":"tcp","address":"0.0.0.0","port":5173,"pid":1,"sessionId":"s_1","name":"vite"}]}"""));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var engine = new FakeEngine();
        var browser = new BrowserViewModel(app.Client!, SynchronousDispatcher.Instance, () => "s_1", engine);
        Assert.Equal(0, supervisor.Count(Methods.PortsList)); // пока панель скрыта — ничего не спрашивает

        browser.Activate();
        await PresentationTest.UntilAsync(() => browser.Links.Count == 1);
        Assert.Equal("http://localhost:5173", browser.Links[0].Url);
        Assert.Equal("s_1", PresentationTest.Params(supervisor.Request(Methods.PortsList), ProtocolJson.Wire.SessionFilterParams).SessionId);
        Assert.True(engine.Visible);
        await PresentationTest.UntilAsync(() => engine.HomeLoads == 2); // старт + перерисовка с плиткой (перерисовка — после ответа портов)

        browser.Deactivate();
        Assert.False(engine.Visible);
    }
}
