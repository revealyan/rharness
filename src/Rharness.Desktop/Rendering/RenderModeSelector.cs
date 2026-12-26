using System.Runtime.InteropServices;
using Avalonia;
using Rharness.Desktop.Updates;

namespace Rharness.Desktop.Rendering;

/// <summary>Режим отрисовки: авто (цепочка GPU → запасные), принудительно GPU или программный (docs/references-2/no-gpu.md).</summary>
public enum RenderMode
{
    Auto,
    Gpu,
    Software,
}

/// <summary>
/// Выбор режима до старта Avalonia (АДР-004, поправка: без GPU приложение работает само — программый адаптер Windows
/// есть везде, опасен только «пустой рендер-цикл»). Ключ <c>--rendering=auto|gpu|software</c> (или <c>RHARNESS_RENDERING</c>);
/// в авто: метка «в прошлый раз рендер падал» → software; сеанс без дисплея или RDP → software (перерисовки по RDP
/// всё равно на CPU — решение по ресерчу). Чистые функции — проверяются тестами без окна.
/// </summary>
internal static class RenderModeSelector
{
    public const string Option = "--rendering=";

    public const string Variable = "RHARNESS_RENDERING";

    /// <summary>Ключ запуска после страховки: показать пояснение «работаю в программном режиме».</summary>
    public const string AfterFallback = "--after-fallback";

    /// <summary>Метка «рендер падал» — файлом в каталоге данных, рядом с update-check.stamp.</summary>
    public static string StampPath => Path.Combine(RharnessData.Root, "render-mode.stamp");

    public static RenderMode FromArgs(string[] args)
    {
        var arg = args.FirstOrDefault(a => a.StartsWith(Option, StringComparison.OrdinalIgnoreCase));
        var value = arg is null ? Environment.GetEnvironmentVariable(Variable) : arg[Option.Length..];
        return value?.ToLowerInvariant() switch
        {
            "gpu" => RenderMode.Gpu,
            "software" => RenderMode.Software,
            _ => RenderMode.Auto, // неизвестное значение — как авто
        };
    }

    /// <summary>Итоговый режим с учётом метки и среды: явные gpu/software — как просят; авто — с правилами.</summary>
    public static RenderMode Resolve(RenderMode requested, bool stampExists, bool userInteractive, bool remoteSession) =>
        requested switch
        {
            RenderMode.Gpu => RenderMode.Gpu,
            RenderMode.Software => RenderMode.Software,
            _ => stampExists || !userInteractive || remoteSession ? RenderMode.Software : RenderMode.Auto,
        };

    public static RenderMode ResolveForThisProcess(RenderMode requested) =>
        Resolve(requested, File.Exists(StampPath), Environment.UserInteractive, IsRemoteSession());

    /// <summary>Опции платформы: цепочка композиций как в АДР-004; software — только программная отрисовка.</summary>
    public static Win32PlatformOptions Options(RenderMode mode)
    {
        var options = new Win32PlatformOptions
        {
            CompositionMode =
            [
                Win32CompositionMode.LowLatencyDxgiSwapChain,
                Win32CompositionMode.WinUIComposition,
                Win32CompositionMode.RedirectionSurface,
            ],
        };
        if (mode == RenderMode.Software)
        {
            options.RenderingMode = [Win32RenderingMode.Software];
        }

        return options;
    }

    public static bool IsGpuPath(RenderMode mode) => mode is RenderMode.Auto or RenderMode.Gpu;

    private const int SmRemoteSession = 0x1000;

    public static bool IsRemoteSession() => GetSystemMetrics(SmRemoteSession) != 0;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);
}
