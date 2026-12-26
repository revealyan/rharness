using Avalonia;
using Avalonia.Logging;
using Rharness.Desktop.Rendering;
using Velopack;

namespace Rharness.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Хук Velopack — первой строкой, до любого Avalonia-кода (задача 15). Установщик и Update.exe запускают оболочку
        // с аргументами --veloapp-install/updated/obsolete/uninstall (и legacy --squirrel-*): хук отрабатывает и завершает
        // процесс здесь (VelopackApp.Run → Exit), окно не создаётся, супервизор-потомок не стартует. Обычный запуск —
        // ничего не делает (не установлен — выходит сразу); скачанное, но не применённое обновление применяет и перезапускает.
        VelopackApp.Build().Run();
        // Режим отрисовки — до старта Avalonia (docs/references-2/no-gpu.md): без GPU, по RDP или после падения рендера —
        // программная отрисовка; иначе цепочка GPU (АДР-004). Headless-тесты проходят мимо — там свои опции платформы.
        var mode = RenderModeSelector.ResolveForThisProcess(RenderModeSelector.FromArgs(args));
        RenderHealthWatch.Attach(mode, RenderModeSelector.StampPath);
        BuildAvaloniaApp(mode).StartWithClassicDesktopLifetime(args);
    }

    public static RenderMode Mode { get; private set; } = RenderMode.Auto;

    // Avalonia живёт только в этом проекте (АДР-004); Diagnostics — только в Debug-сборке.
    public static AppBuilder BuildAvaloniaApp(RenderMode? mode = null)
    {
        Mode = mode ?? Mode;
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(RenderModeSelector.Options(Mode))
            .WithStekloFonts()
            // лог Avalonia — в счётчик ошибок рендер-цикла (страховка «пустое окно»), уровень Warning
            .LogToDelegate(RenderHealthWatch.OnLog, LogEventLevel.Warning, LogArea.Visual);
    }
}
