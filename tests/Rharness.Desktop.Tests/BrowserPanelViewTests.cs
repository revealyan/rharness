using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Rharness.Desktop.Views.Home;
using Rharness.Desktop.Views.Home.Browser;
using Rharness.Presentation.Session.Browser;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Панель «Браузер» в dock (R0.9a, features 3.7): выключена по умолчанию, «+» включает; в headless HWND нет — движок-заглушка,
/// панель рисует причину и плитки портов домашней страницы (ports/list); адрес + Enter → вкладка с title хоста, «+» — вторая вкладка,
/// «✕» закрывает; вкладки остаются у сессии при скрытии/показе панели.</summary>
public sealed class BrowserPanelViewTests : HeadlessTest
{
    private const string Ports =
        """{"ports":[{"protocol":"tcp","address":"0.0.0.0","port":5173,"pid":1,"sessionId":"s_1","name":"vite"},{"protocol":"tcp","address":"127.0.0.1","port":3000,"pid":2,"sessionId":"s_1","name":"node.exe"}]}""";

    private static RpcMessage Ok(RpcMessage request, string json) => RpcMessage.Success(request.Id!.Value, JsonDocument.Parse(json).RootElement.Clone());

    [Fact]
    public async Task Browser_panel_off_by_default_stub_engine_port_tiles_address_enter_tabs_snapshot()
    {
        var supervisor = SessionScenario.Supervisor(fake => fake.On(Methods.PortsList, request => Ok(request, Ports)));
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            var dock = app.Shell!.Dock;
            var browser = session.Panels.Browser;
            window.UpdateLayout();
            Assert.False(dock.Panel("browser")!.IsVisible); // по умолчанию выключена — только в меню «+»
            Assert.Single(browser.Tabs);
            Assert.Equal(BrowserViewModel.HomeUrl, browser.Address);
            Assert.False(browser.IsEngineAvailable); // headless: HWND нет — заглушка
            var before = supervisor.Count(Methods.PortsList); // «Процессы и порты» тоже спрашивает порты
            Assert.False(browser.Links.Count > 0); // панель скрыта — плитки не собираем

            dock.Show("browser");
            dock.Move("browser", "changes");
            window.UpdateLayout();
            await Ui.UntilAsync(() => supervisor.Count(Methods.PortsList) > before); // панель в колонке → порты для плиток
            await Ui.UntilAsync(() => browser.Links.Count == 2);
            var view = window.Find<BrowserPanelView>()!;
            Assert.True(view.IsEffectivelyVisible);
            Assert.Null(window.Find<WebView2Host>()); // настоящего хоста в headless не создаёт
            Assert.NotNull(view.VisibleText("http://localhost:5173")); // плитка домашней — ссылка на порт
            Assert.NotNull(view.VisibleText("http://localhost:3000"));
            Assert.NotNull(view.VisibleText(StubBrowserEngine.DefaultReason));
            window.Snapshot("r09-browser");

            var address = view.Find<TextBox>(box => box.Classes.Contains("address"))!;
            address.Focus();
            address.Text = "example.com";
            window.KeyPress(Key.Return, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            await Ui.Flush();
            Assert.Equal("https://example.com", browser.Address);
            Assert.Equal("example.com", browser.ActiveTab!.Title); // заглушка: title = хост
            Assert.Equal("example.com", view.VisibleText("example.com")!.Text); // подпись вкладки
            Assert.True(browser.CanGoBack);

            window.Click(view.Find<Button>(button => button.Content as string == "+")!);
            await Ui.Flush();
            Assert.Equal(2, browser.Tabs.Count);
            Assert.True(browser.ActiveTab!.IsHome); // новая вкладка — домашняя, своя (пустая) история
            Assert.False(browser.CanGoBack);
            address.Text = "localhost:3000";
            address.Focus(); // после смены вкладки фокус ушёл — как после клика по полю
            window.KeyPress(Key.Return, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            await Ui.Flush();
            Assert.Equal("http://localhost:3000", browser.Address); // локальный хост — http
            Assert.Equal("localhost", browser.ActiveTab!.Title);
            var back = view.Find<Button>(button => button.Content as string == "←")!;
            Assert.True(back.IsEffectivelyEnabled); // команда узнала о «назад» от движка-заглушки
            window.Click(back);
            await Ui.Flush();
            Assert.True(browser.ActiveTab!.IsHome, browser.Address); // назад — на домашнюю

            window.Click(view.Find<Button>(button => button.Content as string == "✕")!);
            await Ui.Flush();
            Assert.Single(browser.Tabs);

            dock.Hide("browser");
            window.UpdateLayout();
            Assert.False(browser.IsEngineAvailable);
            Assert.Single(browser.Tabs); // вкладки у сессии остались
            await Ui.Flush();
            var hidden = supervisor.Count(Methods.PortsList);
            await Task.Delay(100);
            Assert.Equal(hidden, supervisor.Count(Methods.PortsList)); // скрытая — порты больше не спрашивает
        });
    }
}
