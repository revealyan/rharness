namespace Rharness.Supervisor.Processes;

/// <summary>
/// Прирост процессорного времени процесса (<c>cpuMs</c> в <c>ProcessInfo</c>): по двум замерам — текущему и самому старому
/// из окна <see cref="Span"/> (10 с). Первый замер — null; дальше при подписке <c>process/watch</c> с интервалом 2 с это
/// разница с замером ~10 с назад (стабильная цифра для панели), при разовом <c>process/list</c> — с предыдущим вызовом,
/// если он был в пределах окна. Ключ — pid и время старта: переиспользованный pid — другой процесс. Потокобезопасен:
/// пишут обработчики методов и циклы подписок, читают те же.
/// </summary>
public sealed class CpuWindow
{
    public static readonly TimeSpan Span = TimeSpan.FromSeconds(10);

    private readonly object _gate = new();

    private readonly Dictionary<(int Pid, long Started), List<(DateTime At, TimeSpan Total)>> _samples = [];

    /// <summary>Очередной замер процесса: сколько процессорного времени он потратил с начала окна; null — замер первый.</summary>
    public int? Record(ProcessEntry entry, DateTime at)
    {
        if (entry.Metrics is not { } metrics)
        {
            return null;
        }

        var key = (entry.Pid, metrics.StartTime.Ticks);
        lock (_gate)
        {
            if (!_samples.TryGetValue(key, out var list))
            {
                list = _samples[key] = [];
            }

            list.RemoveAll(s => at - s.At > Span);
            int? delta = list.Count > 0 ? (int)Math.Clamp((metrics.TotalCpu - list[0].Total).TotalMilliseconds, 0, int.MaxValue) : null;
            list.Add((at, metrics.TotalCpu));
            return delta;
        }
    }

    /// <summary>Забыть процессы, которых больше нет в дереве (умерли, харнес перезапущен) — иначе копятся на каждую сессию.</summary>
    public void Retain(IReadOnlyCollection<(int Pid, DateTime Started)> alive)
    {
        var keys = alive.Select(a => (a.Pid, a.Started.Ticks)).ToHashSet();
        lock (_gate)
        {
            foreach (var key in _samples.Keys.Where(k => !keys.Contains(k)).ToArray())
            {
                _samples.Remove(key);
            }
        }
    }
}
