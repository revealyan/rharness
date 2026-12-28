using Rharness.Client;
using Rharness.Presentation.Session.Browser;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Панель «Браузер» (R0.9a): вкладки, адресная строка, история по вкладке, title от движка, заглушка по умолчанию. Плитки портов и
/// активация — <c>BrowserViewModelTests.Ports.cs</c>; движок-фейк <see cref="FakeEngine"/> — <c>BrowserViewModelTests.FakeEngine.cs</c>.</summary>
public sealed partial class BrowserViewModelTests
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
}
