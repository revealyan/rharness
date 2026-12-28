using Rharness.Client;
using Rharness.Presentation.Session.Browser;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Панель «Браузер» (R0.9a): вкладки, адресная строка, история по вкладке, title от движка, плитки портов, домашняя страница,
/// активация — движку «скрыто». Движок — фейк (<see cref="FakeEngine"/>): помнит, что ему показывали.</summary>
public sealed class BrowserViewModelTests
{
    private static BrowserViewModel Create(FakeEngine? engine = null, string? sessionId = null) =>
        new(new SupervisorClient(new FakeSupervisor().Transport), SynchronousDispatcher.Instance, () => sessionId, engine);

    [Fact]
    public void Вкладки_НоваяАктивна_Переключение_ЗакрытиеСоседняя_ПоследняяОстаётся()
    {
        var engine = new FakeEngine();
        var browser = Create(engine);
        var first = browser.ActiveTab!;
        Assert.Equal(BrowserViewModel.HomeUrl, first.Url);
        Assert.True(first.IsHome);
        Assert.Equal("Домашняя страница", first.Title);

        browser.Navigate("example.com");
        browser.NewTab();
        Assert.Equal(2, browser.Tabs.Count);
        Assert.True(ReferenceEquals(browser.ActiveTab, browser.Tabs[1]));
        Assert.Equal(BrowserViewModel.HomeUrl, browser.Address);
        Assert.Contains("<title>rharness</title>", engine.Html); // домашняя — HTML с плитками

        browser.Select(first);
        Assert.True(ReferenceEquals(browser.ActiveTab, first));
        Assert.Equal("https://example.com", browser.Address);
        Assert.False(first.IsHome);

        browser.Close(first);
        Assert.Single(browser.Tabs);
        Assert.True(ReferenceEquals(browser.ActiveTab, browser.Tabs[0])); // правая соседняя
        browser.Close(browser.Tabs[0]);
        Assert.Single(browser.Tabs); // последнюю не закрываем
    }

    [Fact]
    public void Адрес_Нормализация_История_НазадВперёд()
    {
        var engine = new FakeEngine();
        var browser = Create(engine);
        Assert.Equal("https://example.com/a?b=1", BrowserViewModel.Normalize("  example.com/a?b=1 "));
        Assert.Equal("http://localhost:3000", BrowserViewModel.Normalize("localhost:3000"));
        Assert.Equal("http://127.0.0.1:8080/x", BrowserViewModel.Normalize("127.0.0.1:8080/x"));
        Assert.Equal(BrowserViewModel.HomeUrl, BrowserViewModel.Normalize("   "));
        Assert.Equal("about:blank", BrowserViewModel.Normalize("about:blank"));

        browser.Navigate("example.com");
        browser.Navigate("http://localhost:3000");
        Assert.Equal(["about:home", "https://example.com", "http://localhost:3000"], browser.ActiveTab!.History);
        Assert.True(browser.CanGoBack);
        Assert.False(browser.CanGoForward);
        Assert.False(browser.GoBackCommand.CanExecute == false);

        browser.GoBack();
        Assert.Equal("https://example.com", browser.Address);
        Assert.True(browser.CanGoForward);
        browser.GoForward();
        Assert.Equal("http://localhost:3000", browser.Address);
        browser.GoBack();
        browser.Navigate("example.org");
        Assert.False(browser.CanGoForward); // хвост истории сброшен
        Assert.Equal(["about:home", "https://example.com", "https://example.org"], browser.ActiveTab!.History);
        Assert.Equal(["https://example.com", "http://localhost:3000", "https://example.com", "http://localhost:3000", "https://example.com", "https://example.org"], engine.Visits);
        browser.Home();
        Assert.Equal(BrowserViewModel.HomeUrl, browser.Address);
        Assert.True(browser.IsHome);
    }

    [Fact]
    public void Движок_TitleВоВкладку_РедиректЗаменяетЗапись_КликПоСсылкеДобавляет()
    {
        var engine = new FakeEngine();
        var browser = Create(engine);
        var tab = browser.ActiveTab!;
        browser.Navigate("http://example.com");
        engine.Redirect("https://example.com/"); // http → https во время загрузки
        engine.Finish("Example Domain");
        Assert.Equal("Example Domain", tab.Title);
        Assert.Equal("https://example.com/", tab.Url);
        Assert.Equal(["about:home", "https://example.com/"], tab.History); // редирект — та же запись
        Assert.Equal("https://example.com/", browser.Address);

        engine.Click("https://example.com/page"); // ссылка на странице
        engine.Finish("Page");
        Assert.Equal("Page", tab.Title);
        Assert.Equal(["about:home", "https://example.com/", "https://example.com/page"], tab.History);

        engine.Blank(); // NavigateToString домашней (origin about:blank) не меняет адрес вкладки
        Assert.Equal("https://example.com/page", tab.Url);
    }

    [Fact]
    public void БезДвижка_ЗаглушкаПоУмолчанию_КомандыСледуютЗаИсторией()
    {
        var browser = Create(); // движок не передан — заглушка, как в headless-панели
        Assert.False(browser.IsEngineAvailable);
        Assert.Equal(StubBrowserEngine.DefaultReason, browser.UnavailableReason);
        Assert.False(browser.GoBackCommand.CanExecute);
        browser.Navigate("example.com");
        Assert.True(browser.GoBackCommand.CanExecute); // события заглушки -> view-model -> команда
        Assert.True(browser.GoBackCommand.CanExecute);
        browser.GoBack();
        Assert.True(browser.IsHome);
        Assert.True(browser.GoForwardCommand.CanExecute);
    }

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
        Assert.Equal(2, engine.HomeLoads); // старт + перерисовка с плиткой

        browser.Deactivate();
        Assert.False(engine.Visible);
    }

    /// <summary>Движок-фейк: помнит адреса и HTML, «отдаёт» события как WebView2 (адрес → конец загрузки с title).</summary>
    private sealed class FakeEngine : IBrowserEngine
    {
        public bool IsAvailable => true;

        public string? UnavailableReason => null;

        public string? UnavailableHelpUrl => null;

        public string Url { get; private set; } = string.Empty;

        public string? Title { get; private set; }

        public bool IsLoading { get; private set; }

        public bool CanGoBack => false;

        public bool CanGoForward => false;

        public bool? Visible { get; private set; }

        public List<string> Visits { get; } = [];

        public string Html { get; private set; } = string.Empty;

        public int HomeLoads { get; private set; }

        public event EventHandler? StateChanged;

        public void Navigate(string url)
        {
            Visits.Add(url);
            Url = url;
            IsLoading = true;
            Changed();
        }

        public void NavigateToString(string html, string url)
        {
            Html = html;
            Url = url;
            HomeLoads++;
            Changed();
        }

        public void Redirect(string to)
        {
            Url = to;
            Changed();
        }

        public void Blank()
        {
            Url = "about:blank";
            Changed();
        }

        public void Click(string url)
        {
            Url = url;
            IsLoading = true;
            Changed();
        }

        public void Finish(string title)
        {
            Title = title;
            IsLoading = false;
            Changed();
        }

        public void GoBack() => throw new NotSupportedException();

        public void GoForward() => throw new NotSupportedException();

        public void Reload() => throw new NotSupportedException();

        public Task<string> Execute(string javaScript) => Task.FromResult("null");

        public void SetVisible(bool visible) => Visible = visible;

        public void Dispose()
        {
        }

        private void Changed() => StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
