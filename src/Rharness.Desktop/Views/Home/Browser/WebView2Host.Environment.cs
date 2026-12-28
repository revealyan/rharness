using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Rharness.Desktop.Updates;

namespace Rharness.Desktop.Views.Home.Browser;

/// <summary>
/// Среда WebView2: один <see cref="CoreWebView2Environment"/> на процесс (создаётся при первом хосте), профиль — папка в каталоге
/// данных (<c>RHARNESS_DATA_DIR</c> для изолированных запусков); проверка runtime — до создания хоста (<see cref="BrowserPanelView"/>
/// без runtime показывает причину и ссылку).
/// </summary>
public sealed partial class WebView2Host
{
    public const string RuntimeHelpUrl = "https://developer.microsoft.com/microsoft-edge/webview2/";

    private static readonly Lazy<Task<CoreWebView2Environment>> SharedEnvironment = new(() => CoreWebView2Environment.CreateAsync(null, ProfileFolder));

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
}
