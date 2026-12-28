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

    public BrowserPanelView()
    {
        InitializeComponent();
        AttachedToVisualTree += (_, _) => EnsureEngine();
        DetachedFromVisualTree += (_, _) => ReleaseEngine();
        DataContextChanged += (_, _) => EnsureEngine();
        AddressLine.AddHandler(KeyDownEvent, OnAddressKeyDown, RoutingStrategies.Tunnel); // Enter в строке — переход
    }

    /// <summary>
    /// True — окно умеет дочерние HWND (Windows, не headless); иначе страница не показывается. <c>INativeControlHostImpl</c> —
    /// внутренний тип Avalonia, поэтому headless узнаём по реализации окна: у headless-платформы её имя содержит «Headless»
    /// (NativeControlHost без этой фичи HWND не создаёт — значит, промах безопасен: страница просто осталась бы пустой).
    /// </summary>
    internal static bool CanHostNativeControl(TopLevel? topLevel) =>
        OperatingSystem.IsWindows() && topLevel?.PlatformImpl is { } impl && !impl.GetType().FullName!.Contains("Headless", StringComparison.Ordinal);

    private void EnsureEngine()
    {
        if (_host is not null || DataContext is not BrowserViewModel browser || !CanHostNativeControl(TopLevel.GetTopLevel(this)))
        {
            return;
        }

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

    private void ReleaseEngine()
    {
        if (DataContext is BrowserViewModel browser)
        {
            browser.Engine = new StubBrowserEngine(); // хост закрыт — view-model остаётся с вкладками
        }

        Page.Content = null;
        _host?.Dispose();
        _host = null;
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
