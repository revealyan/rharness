using System.Diagnostics;

namespace Rharness.Desktop.Rendering;

/// <summary>
/// Страховка «пустой рендер-цикл» (AvaloniaUI/Avalonia#23196: устройство создано, swap chain падает на первом кадре —
/// пустое окно и «Exception in render loop» каждый кадр, Avalonia сама не выходит): <see cref="Threshold"/> таких строк
/// за первые <see cref="Window"/> секунд → метка «рендер падал» и один перезапуск в программном режиме. Чистая логика
/// с подставными часами и файловыми операциями — проверяется тестами без окна.
/// </summary>
internal sealed class RenderHealthMonitor(
    Func<DateTime> utcNow,
    Action writeStamp,
    Action clearStamp,
    Action fallback)
{
    public const string ErrorText = "Exception in render loop";

    public TimeSpan Window { get; init; } = TimeSpan.FromSeconds(15);

    public int Threshold { get; init; } = 5;

    /// <summary>Столько секунд без ошибок рендера в GPU-режиме — метка снимается (следующий старт снова авто).</summary>
    public TimeSpan HealthyAfter { get; init; } = TimeSpan.FromSeconds(60);

    private DateTime? _startedAt;

    private int _errors;

    private bool _fired;

    public int Errors => _errors;

    public bool Fired => _fired;

    /// <summary>Первая строка лога запускает окно наблюдения.</summary>
    public void OnLog(string line)
    {
        _startedAt ??= utcNow();
        if (!line.Contains(ErrorText, StringComparison.Ordinal) || utcNow() - _startedAt >= Window)
        {
            return;
        }

        _errors++;
        if (_errors >= Threshold && !_fired)
        {
            _fired = true;
            writeStamp();
            fallback();
        }
    }

    /// <summary>Вызывается через <see cref="HealthyAfter"/> после старта: GPU-режим без падений — метку снять.</summary>
    public void OnHealthyTimeout(bool gpuPath)
    {
        if (gpuPath && !_fired && _errors < Threshold && (_startedAt is null || utcNow() - _startedAt >= HealthyAfter))
        {
            clearStamp();
        }
    }
}

/// <summary>
/// Клей к Avalonia: публичный лог-синк (<c>LogToDelegate</c>) считает ошибки рендер-цикла; <see cref="Fallback"/> ставит
/// <c>App</c> после старта (перезапуск с <c>--rendering=software</c>). Для тестов — <see cref="Monitor"/> с подставными часами.
/// </summary>
internal static class RenderHealthWatch
{
    private static RenderHealthMonitor? _monitor;

    public static Action? Fallback { get; set; }

    /// <summary>Число ошибок рендер-цикла в окне старта (для тестов и лога).</summary>
    public static int Errors => _monitor?.Errors ?? 0;

    public static RenderHealthMonitor Attach(RenderMode mode, string stampPath, Func<DateTime>? utcNow = null)
    {
        _monitor = new RenderHealthMonitor(
            utcNow ?? (() => DateTime.UtcNow),
            () => WriteStamp(stampPath),
            () => ClearStamp(stampPath),
            () => Fallback?.Invoke());
        _ = Task.Run(() => HealthyTimeoutAsync(_monitor, RenderModeSelector.IsGpuPath(mode)));
        return _monitor;
    }

    public static void OnLog(string line) => _monitor?.OnLog(line);

    /// <summary>После старта — ждём <see cref="RenderHealthMonitor.HealthyAfter"/>; GPU-режим без падений — метку снять.</summary>
    public static async Task HealthyTimeoutAsync(RenderHealthMonitor monitor, bool gpuPath)
    {
        await Task.Delay(monitor.HealthyAfter);
        monitor.OnHealthyTimeout(gpuPath);
    }

    private static void WriteStamp(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "software");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // метка — страховка, не обязанность
        }
    }

    public static void ClearStamp(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
