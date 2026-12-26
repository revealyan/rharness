using System.Runtime.Versioning;
using Rharness.Protocol;

namespace Rharness.Supervisor.Processes;

/// <summary>
/// Один замок сессии для <c>process/list</c>, <c>ports/list</c> и снимка подписки: дерево потомков харнеса (<see cref="ProcessTree"/>)
/// с метриками и приростом CPU (<see cref="CpuWindow"/>), порты — только те, чей владелец в дереве. Разовые методы и циклы
/// подписок делят один экземпляр — окно CPU накапливается и от разовых вызовов.
/// </summary>
public sealed class ProcessSampler(IProcessTable processes, IPortTable ports)
{
    private readonly CpuWindow _cpu = new();

    /// <summary>Windows: настоящий ToolHelp + IpHelper; по экземпляру на SessionManager — окно CPU не делится между менеджерами.
    /// Вызывающие проверяют <c>OperatingSystem.IsWindows()</c>.</summary>
    [SupportedOSPlatform("windows")]
    public static ProcessSampler CreateSystem() => new(new SystemProcessTable(), new SystemPortTable());

    /// <summary>Дерево <paramref name="rootPid"/> (процесс харнеса) и порты его процессов на момент <paramref name="at"/>.</summary>
    public (ProcessInfo[] Processes, PortInfo[] Ports) Sample(string sessionId, int rootPid, DateTime at)
    {
        var entries = ProcessTree.Descendants(processes, rootPid);
        var infos = entries.Select(e => new ProcessInfo(
            e.Pid, e.ParentPid, e.Name, sessionId, e.Metrics?.StartTime, _cpu.Record(e, at), WorkingSetMb(e.Metrics))).ToArray();

        var names = entries.GroupBy(e => e.Pid).ToDictionary(g => g.Key, g => g.First().Name); // pid в дереве один, но страхуемся
        var own = ports.Listening()
            .Where(p => names.ContainsKey(p.Pid))
            .Select(p => new PortInfo(p.Protocol, p.Address, p.Port, p.Pid, sessionId, names[p.Pid]))
            .ToArray();
        _cpu.Retain(entries.Where(e => e.Metrics is not null).Select(e => (e.Pid, e.Metrics!.StartTime)).ToList());
        return (infos, own);
    }

    private static double? WorkingSetMb(ProcessMetrics? metrics) => metrics is null ? null : Math.Round(metrics.WorkingSetBytes / 1024.0 / 1024.0, 1);
}
