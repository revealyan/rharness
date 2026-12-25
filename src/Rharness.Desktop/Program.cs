using Avalonia;

namespace Rharness.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    // Avalonia живёт только в этом проекте (АДР-004); Diagnostics — только в Debug-сборке.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new Win32PlatformOptions
            {
                // Композиция через DXGI swap chain, а не Windows.UI.Composition (дефолт 11.x на Windows): режим WinUI
                // держит самоподдерживающийся цикл коммитов по vsync (RequestCommitAsync без условий) — окно в простое
                // тратит ~4 % ядра на пустых кадрах (замер 2026-12-25), а бюджет АДР-004 — 0 %. Акрила, блюра и
                // прозрачности в «Стекле» нет — терять нечего. Запасной ряд как у Avalonia: WinUI (swap chain
                // недоступен — старые системы), затем программная отрисовка.
                CompositionMode =
                [
                    Win32CompositionMode.LowLatencyDxgiSwapChain,
                    Win32CompositionMode.WinUIComposition,
                    Win32CompositionMode.RedirectionSurface,
                ],
            })
            .WithInterFont()
            .LogToTrace();
}
