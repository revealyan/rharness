using Avalonia;
using Avalonia.Win32;
using Rharness.Desktop.Rendering;
using Xunit;

namespace Rharness.Desktop.Tests;

/// <summary>
/// Выбор режима отрисовки и страховка «пустой рендер-цикл» (docs/references-2/no-gpu.md): чистая логика без окна —
/// ключи, правила авто (метка, сеанс без дисплея, RDP), опции платформы, счётчик ошибок и метка.
/// </summary>
public class RenderingTests
{
    [Theory]
    [InlineData("--rendering=software", null, RenderMode.Software)]
    [InlineData("--rendering=GPU", null, RenderMode.Gpu)]
    [InlineData("--rendering=auto", null, RenderMode.Auto)]
    [InlineData("--rendering=nonsense", null, RenderMode.Auto)]
    [InlineData(null, "software", RenderMode.Software)]
    [InlineData(null, "gpu", RenderMode.Gpu)]
    [InlineData(null, null, RenderMode.Auto)]
    public void КлючИлиПеременная_ЗадаютРежим(string? arg, string? variable, RenderMode expected)
    {
        Environment.SetEnvironmentVariable(RenderModeSelector.Variable, variable);
        try
        {
            string[] args = arg is null ? [] : [arg];
            Assert.Equal(expected, RenderModeSelector.FromArgs(args));
        }
        finally
        {
            Environment.SetEnvironmentVariable(RenderModeSelector.Variable, null);
        }
    }

    [Theory]
    [InlineData(RenderMode.Gpu, true, true, true, RenderMode.Gpu)]
    [InlineData(RenderMode.Software, false, true, false, RenderMode.Software)]
    [InlineData(RenderMode.Auto, true, true, false, RenderMode.Software)] // метка «в прошлый раз падал»
    [InlineData(RenderMode.Auto, false, false, false, RenderMode.Software)] // сеанс без дисплея
    [InlineData(RenderMode.Auto, false, true, true, RenderMode.Software)] // RDP
    [InlineData(RenderMode.Auto, false, true, false, RenderMode.Auto)]
    public void Авто_ПрименяетПравилаСреды(RenderMode requested, bool stamp, bool interactive, bool remote, RenderMode expected) =>
        Assert.Equal(expected, RenderModeSelector.Resolve(requested, stamp, interactive, remote));

    [Fact]
    public void Software_ТолькоПрограммнаяОтрисовка_Auto_ЦепочкаПоУмолчанию()
    {
        Assert.Equal([Win32RenderingMode.Software], RenderModeSelector.Options(RenderMode.Software).RenderingMode);
        var auto = RenderModeSelector.Options(RenderMode.Auto);
        Assert.DoesNotContain(Win32RenderingMode.Software, auto.RenderingMode.Take(1)); // GPU первым
        Assert.Equal(Win32CompositionMode.LowLatencyDxgiSwapChain, auto.CompositionMode[0]); // АДР-004: композиция DXGI
    }

    [Fact]
    public void Монитор_ПятьОшибокЗаОкно_МеткаИОдинПерезапуск()
    {
        var now = DateTime.UtcNow;
        var stamps = 0;
        var clears = 0;
        var fallbacks = 0;
        var monitor = new RenderHealthMonitor(() => now, () => stamps++, () => clears++, () => fallbacks++);

        for (var i = 0; i < 4; i++)
        {
            monitor.OnLog("[Visual] Exception in render loop: DXGI_ERROR");
        }

        Assert.Equal(0, fallbacks);
        now += TimeSpan.FromSeconds(14);
        monitor.OnLog("Exception in render loop");
        Assert.Equal(1, fallbacks);
        Assert.Equal(1, stamps);
        monitor.OnLog("Exception in render loop");
        Assert.Equal(1, fallbacks); // один раз
        Assert.True(monitor.Fired);
    }

    [Fact]
    public void Монитор_ОшибкиПослеОкна_ИлиДругие_НеСчитаются()
    {
        var now = DateTime.UtcNow;
        var fallbacks = 0;
        var clears = 0;
        var monitor = new RenderHealthMonitor(() => now, () => { }, () => clears++, () => fallbacks++);
        monitor.OnLog("[Binding] что-то не то");
        now += TimeSpan.FromSeconds(20);
        for (var i = 0; i < 10; i++)
        {
            monitor.OnLog("Exception in render loop"); // поздно — окно прошло
        }

        Assert.Equal(0, fallbacks);
        Assert.False(monitor.Fired);
    }

    [Fact]
    public void Монитор_ЗдоровыйGpuРежимЧерезМинуту_МеткаСнимается_Software_Остаётся()
    {
        var now = DateTime.UtcNow;
        var clears = 0;
        var gpu = new RenderHealthMonitor(() => now, () => { }, () => clears++, () => { });
        gpu.OnLog("[Visual] окно создано");
        now += TimeSpan.FromSeconds(61);
        gpu.OnHealthyTimeout(gpuPath: true);
        Assert.Equal(1, clears);

        var software = new RenderHealthMonitor(() => now, () => { }, () => clears++, () => { });
        software.OnHealthyTimeout(gpuPath: false);
        Assert.Equal(1, clears); // software по метке — метку не трогаем (иначе цикл авто→падение→software→авто)
    }
}
