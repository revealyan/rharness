using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using System.ComponentModel;
using Rharness.Desktop.Views.Home.Browser;
using Rharness.Presentation.Session.Browser;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Панель «Браузер» (R0.9a): всё биндингами к <c>BrowserViewModel</c>, кода — подключение движка. В окне Windows с NativeControlHost
/// (не headless) — <see cref="WebView2Host"/> (профиль в каталоге данных); без WebView2 Runtime — заглушка с причиной и ссылкой;
/// в headless и не на Windows — заглушка (плитки портов и причина). При уходе из дерева (смена сессии, скрытие панели)
/// хост освобождается — HWND не живут дольше панели.
/// </summary>
public partial class BrowserPanelView : UserControl
{
    private WebView2Host? _host;
    private BrowserViewModel? _owner;

    public BrowserPanelView()
    {
        InitializeComponent();
        AttachedToVisualTree += (_, _) => EnsureEngine();
        DetachedFromVisualTree += (_, _) => ReleaseEngine();
        DataContextChanged += (_, _) => EnsureEngine();
        AddressLine.AddHandler(KeyDownEvent, OnAddressKeyDown, RoutingStrategies.Tunnel); // Enter в строке — переход
        // Как в браузере: строка, получившая фокус (клик, Tab), выделяет адрес целиком. Выделение — после обработки клика
        // самим полем (иначе каретка по клику его снимет): отпускание кнопки и Post по фокусу.
        AddressLine.PointerReleased += (_, _) => AddressLine.SelectAll();
        AddressLine.GotFocus += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(AddressLine.SelectAll);
    }

    /// <summary>
    /// True — окно умеет дочерние HWND (Windows, не headless); иначе страница не показывается. <c>INativeControlHostImpl</c> —
    /// внутренний тип Avalonia, поэтому headless узнаём по реализации окна: у headless-платформы её имя содержит «Headless»
    /// (NativeControlHost без этой фичи HWND не создаёт — значит, промах безопасен: страница просто осталась бы пустой).
    /// </summary>
    internal static bool CanHostNativeControl(TopLevel? topLevel) =>
        OperatingSystem.IsWindows() && topLevel?.PlatformImpl is { } impl && !impl.GetType().FullName!.Contains("Headless", StringComparison.Ordinal);

    /// <summary>
    /// Avalonia переиспользует вид при смене сессии (тот же DataTemplate — меняется только DataContext), поэтому движок
    /// привязываем к view-model: другой view-model — старый хост закрыт (HWND движка освобождены), новому — свой.
    /// </summary>
    private void EnsureEngine()
    {
        if (DataContext is not BrowserViewModel browser || ReferenceEquals(browser, _owner) || !CanHostNativeControl(TopLevel.GetTopLevel(this)))
        {
            return;
        }

        ReleaseEngine();
        _owner = browser;
        if (WebView2Host.RuntimeUnavailableReason() is { } reason)
        {
            browser.Engine = new StubBrowserEngine(reason, WebView2Host.RuntimeHelpUrl);
            return;
        }

        var host = new WebView2Host();
        Page.Content = host;
        _host = host;
        browser.Engine = host;
    }

    /// <summary>Хост закрыт, view-model остаётся с вкладками (заглушка до следующего подключения).</summary>
    private void ReleaseEngine()
    {
        if (_owner is { } owner)
        {
            owner.Engine = new StubBrowserEngine();
        }

        Page.Content = null;
        _host?.Dispose();
        _host = null;
        _owner = null;
    }

    private void OnAddressKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Return && DataContext is BrowserViewModel browser && !string.IsNullOrWhiteSpace(AddressLine.Text)) // в панели одно поле — адрес
        {
            e.Handled = true;
            browser.Navigate(AddressLine.Text); // строка уже обновила Address (TwoWay), нормализацию делает view-model
        }
    }

    private void OnTileClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string url } && DataContext is BrowserViewModel browser)
        {
            browser.Navigate(url);
        }
    }

    private void OnHelpClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string url })
        {
            OpenExternal(url);
        }
    }

    /// <summary>Ссылка — браузером по умолчанию (у панели «Файлы» — тот же приём для «↗»).</summary>
    private static void OpenExternal(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or COMException)
        {
            System.Diagnostics.Debug.WriteLine("open url: " + error.Message);
        }
    }
}
