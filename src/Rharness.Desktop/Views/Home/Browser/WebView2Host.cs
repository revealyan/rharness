using Avalonia;
using Avalonia.Controls;
using System.Runtime.InteropServices;
using Avalonia.Platform;
using Microsoft.Web.WebView2.Core;
using Rharness.Desktop.Updates;
using Rharness.Presentation.Session.Browser;

namespace Rharness.Desktop.Views.Home.Browser;

/// <summary>
/// Хост WebView2 в панели «Браузер» (R0.9a, features 3.7): <see cref="NativeControlHost"/> — в окне Windows создаёт дочерний HWND
/// (<c>CreateNativeControlCore</c>, дефолтный ребёнок Avalonia), в нём — <see cref="CoreWebView2Controller"/> (Bounds (0,0,w,h),
/// <c>UseRasterizationScale</c>: размеры в DIP, масштаб = RenderScaling окна). Headless/не-Windows — без <c>INativeControlHostImpl</c>,
/// HWND не создаётся, движок остаётся «не подключён» (<see cref="BrowserPanelView"/> тогда показывает заглушку).
/// Реализует <see cref="IBrowserEngine"/> для <see cref="BrowserViewModel"/>; профиль — <c>&lt;каталог данных&gt;\browser</c>
/// (логины/куки живут между запусками). При уходе из дерева (смена сессии, закрытие панели) контроллер закрывается —
/// дочерние HWND не текут (<c>DestroyNativeControlCore</c>). События страницы — <c>WebView2Host.Core.cs</c>.
/// </summary>
public sealed partial class WebView2Host : NativeControlHost, IBrowserEngine
{
    public const string RuntimeHelpUrl = "https://developer.microsoft.com/microsoft-edge/webview2/";

    private static readonly Lazy<Task<CoreWebView2Environment>> SharedEnvironment = new(() => CoreWebView2Environment.CreateAsync(null, ProfileFolder));

    private CoreWebView2Controller? _controller;
    private CoreWebView2? _core;
    private bool _destroyed;
    private IntPtr _hwnd;
    private string? _homeHtml;
    private string _url = string.Empty;
    private string? _title;
    private bool _isLoading;
    private bool _isVisible = true;

    /// <summary>Профиль браузера — в каталоге данных (<c>RHARNESS_DATA_DIR</c> для изолированных запусков).</summary>
    public static string ProfileFolder => Path.Combine(RharnessData.Root, "browser");

    /// <summary>null — WebView2 Runtime установлен; иначе текст для панели («Нужен WebView2 Runtime — установить»).</summary>
    public static string? RuntimeUnavailableReason()
    {
        if (!OperatingSystem.IsWindows())
        {
            return "Браузер показывается только в Windows.";
        }

        try
        {
            return CoreWebView2Environment.GetAvailableBrowserVersionString().Length > 0 ? null : "Нужен WebView2 Runtime — установить.";
        }
        catch (WebView2RuntimeNotFoundException)
        {
            return "Нужен WebView2 Runtime — установить.";
        }
        catch (Exception error) when (error is DllNotFoundException or InvalidOperationException or COMException)
        {
            return "WebView2 недоступен: " + error.Message;
        }
    }

    public bool IsAvailable => true;

    public string? UnavailableReason => null;

    public string? UnavailableHelpUrl => null;

    public string Url => _url;

    public string? Title => _title;

    public bool IsLoading => _isLoading;

    public bool CanGoBack => _core?.CanGoBack == true;

    public bool CanGoForward => _core?.CanGoForward == true;

    public event EventHandler? StateChanged;

    /// <summary>HWND создан (контрол в окне): движок — асинхронно; до его готовности адреса запоминаются.</summary>
    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        var handle = base.CreateNativeControlCore(parent);
        _hwnd = handle.Handle;
        _destroyed = false;
        _ = InitializeAsync(_hwnd);
        return handle;
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        _destroyed = true;
        _hwnd = IntPtr.Zero;
        CloseController();
        base.DestroyNativeControlCore(control);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this) is Window window)
        {
            window.ScalingChanged += OnScalingChanged;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is Window window)
        {
            window.ScalingChanged -= OnScalingChanged;
        }

        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateBounds();
    }

    private async Task InitializeAsync(IntPtr hwnd)
    {
        try
        {
            var environment = await SharedEnvironment.Value; // UI-поток: продолжение — через SynchronizationContext Avalonia
            if (_destroyed || hwnd != _hwnd)
            {
                return;
            }

            var controller = await environment.CreateCoreWebView2ControllerAsync(hwnd);
            if (_destroyed || hwnd != _hwnd)
            {
                controller.Close(); // контрол ушёл из окна, пока создавался — не оставляем HWND
                return;
            }

            _controller = controller;
            _core = controller.CoreWebView2;
            controller.DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x14, 0x16, 0x1b); // фон панели, без белой вспышки
            controller.BoundsMode = CoreWebView2BoundsMode.UseRasterizationScale;
            AttachCore(_core);
            UpdateBounds();
            controller.IsVisible = _isVisible;
            if (_homeHtml is { } html)
            {
                _core.NavigateToString(html);
            }
            else if (_url.Length > 0)
            {
                _core.Navigate(_url);
            }
        }
        catch (Exception error)
        {
            System.Diagnostics.Debug.WriteLine("WebView2: " + error.Message);
        }
    }

    private void OnScalingChanged(object? sender, EventArgs e) => UpdateBounds();

    /// <summary>Размер страницы = размеру хоста (DIP; физический — движок умножает на RasterizationScale).</summary>
    private void UpdateBounds()
    {
        if (_controller is not { } controller)
        {
            return;
        }

        if (TopLevel.GetTopLevel(this) is { } top)
        {
            controller.RasterizationScale = top.RenderScaling;
        }

        controller.Bounds = new System.Drawing.Rectangle(0, 0, Math.Max(0, (int)Math.Ceiling(Bounds.Width)), Math.Max(0, (int)Math.Ceiling(Bounds.Height)));
    }

    private void CloseController()
    {
        if (_controller is { } controller)
        {
            DetachCore();
            _core = null;
            _controller = null;
            controller.Close(); // HWND движка и его процессы — освобождаются
        }
    }

    public void Dispose() => CloseController();

    private void Changed() => StateChanged?.Invoke(this, EventArgs.Empty);
}
