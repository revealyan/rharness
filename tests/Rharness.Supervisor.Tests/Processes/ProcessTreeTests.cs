using Rharness.Protocol;
using Rharness.Supervisor.Processes;

namespace Rharness.Supervisor.Tests.Processes;

/// <summary>Подменяемые таблицы ОС: процессы с метриками и слушающие порты — как их отдали бы ToolHelp и IpHelper.</summary>
internal sealed class FakeTables : IProcessTable, IPortTable
{
    private static readonly DateTime T0 = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);

    public List<ProcessRow> Rows { get; } = [];

    /// <summary>pid → (через сколько секунд после T0 стартовал, процессорное время на текущий момент, рабочий набор); нет — метрик нет.</summary>
    public Dictionary<int, (int StartedAfter, TimeSpan Cpu, long WorkingSet)> Metrics { get; } = [];

    public List<PortRow> Ports { get; } = [];

    IReadOnlyList<ProcessRow> IProcessTable.Rows() => Rows;

    ProcessMetrics? IProcessTable.Metrics(int pid) => Metrics.TryGetValue(pid, out var m)
        ? new ProcessMetrics(T0.AddSeconds(m.StartedAfter), m.Cpu, m.WorkingSet)
        : null;

    IReadOnlyList<PortRow> IPortTable.Listening() => Ports;

    public FakeTables Add(int pid, int parent, string name, int startedAfter, TimeSpan? cpu = null, long workingSet = 10 * 1024 * 1024)
    {
        Rows.Add(new ProcessRow(pid, parent, name));
        Metrics[pid] = (startedAfter, cpu ?? TimeSpan.Zero, workingSet);
        return this;
    }
}

/// <summary>
/// Дерево потомков и замок: обход в ширину от pid харнеса, свёртка по времени старта против переиспользования pid, чужие
/// процессы в дерево не попадают, порты — только владельцев из дерева, <c>cpuMs</c> — null на первом замере и прирост на втором.
/// </summary>
public class ProcessTreeTests
{
    [Fact]
    public void Дерево_ВШирину_ОтКорня_СВнуками()
    {
        var tables = new FakeTables()
            .Add(100, 1, "node.exe", 0, cpu: TimeSpan.FromMilliseconds(500))
            .Add(200, 100, "bash.exe", 5)
            .Add(300, 200, "git.exe", 7)
            .Add(400, 100, "sh.exe", 6)
            .Add(999, 1, "explorer.exe", 0); // чужой — брат харнеса, не потомок

        var entries = ProcessTree.Descendants(tables, 100);
        Assert.Equal(new[] { 100, 200, 400, 300 }, entries.Select(e => e.Pid).ToArray());
        Assert.Equal(new[] { 1, 100, 100, 200 }, entries.Select(e => e.ParentPid).ToArray());
        Assert.Equal("git.exe", entries[^1].Name);
        Assert.Equal(new DateTime(2026, 12, 26, 12, 0, 7, DateTimeKind.Utc), entries[^1].Metrics!.StartTime);
    }

    [Fact]
    public void ПереиспользованныйPid_РебёнокСтаршеРодителя_Чужой_БезМетрикНеОтбрасываем()
    {
        var tables = new FakeTables()
            .Add(100, 1, "node.exe", 100) // харнес стартовал на 100-й секунде
            .Add(200, 100, "ping.exe", 50) // «ребёнок» старше родителя: pid 100 раньше принадлежал другому процессу
            .Add(300, 100, "bash.exe", 110) // настоящий ребёнок
            .Add(400, 300, "sleep.exe", 120);
        tables.Metrics.Remove(400); // метрик нет (доступ закрыт) — не отбрасываем: опровергнуть родительство нельзя

        var entries = ProcessTree.Descendants(tables, 100);
        Assert.Equal(new[] { 100, 300, 400 }, entries.Select(e => e.Pid).ToArray());
        Assert.Null(entries[^1].Metrics);
    }

    [Fact]
    public void КорняНет_Пусто_МетрикиКэшируютсяНаОдинЗамер()
    {
        var tables = new FakeTables().Add(200, 100, "bash.exe", 1);
        Assert.Empty(ProcessTree.Descendants(tables, 100));

        var counting = new CountingMetrics();
        counting.Add(1, 0, "a").Add(2, 1, "b").Add(3, 1, "c");
        ProcessTree.Descendants(counting, 1);
        Assert.Equal(1, counting.Reads[1]); // корень читан один раз, несмотря на двух сыновей
    }

    [Fact]
    public void Замок_ПортыТолькоИзДерева_CpuNullПотомПрирост_РабочийНаборВМб()
    {
        var tables = new FakeTables().Add(100, 1, "node.exe", 0, cpu: TimeSpan.FromMilliseconds(1000), workingSet: 182 * 1024 * 1024 + 300 * 1024)
            .Add(200, 100, "bash.exe", 1, cpu: TimeSpan.FromMilliseconds(40));
        tables.Ports.AddRange(
        [
            new PortRow(PortProtocol.Tcp, "0.0.0.0", 3000, 100),
            new PortRow(PortProtocol.Udp, "127.0.0.1", 5353, 200),
            new PortRow(PortProtocol.Tcp, "127.0.0.1", 8080, 999), // чужой pid
        ]);
        var sampler = new ProcessSampler(tables, tables);
        var at = new DateTime(2026, 12, 26, 12, 0, 5, DateTimeKind.Utc);

        var first = sampler.Sample("s_1", 100, at);
        Assert.Equal(new[] { 100, 200 }, first.Processes.Select(p => p.Pid).ToArray());
        Assert.All(first.Processes, p => Assert.Null(p.CpuMs)); // первый замер
        Assert.Equal(182.3, first.Processes[0].WorkingSetMb);
        Assert.Equal("s_1", first.Processes[0].SessionId);
        Assert.Equal(new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc), first.Processes[0].StartTime);
        Assert.Equal(
            new (PortProtocol, string, int, int, string?)[] { (PortProtocol.Tcp, "0.0.0.0", 3000, 100, "node.exe"), (PortProtocol.Udp, "127.0.0.1", 5353, 200, "bash.exe") },
            first.Ports.Select(p => (p.Protocol, p.Address, p.Port, p.Pid, p.Name)).ToArray());

        tables.Metrics[100] = (0, TimeSpan.FromMilliseconds(1800), 0);
        tables.Metrics[200] = (1, TimeSpan.FromMilliseconds(45), 0);
        var second = sampler.Sample("s_1", 100, at.AddSeconds(5));
        Assert.Equal(new int?[] { 800, 5 }, second.Processes.Select(p => p.CpuMs).ToArray());

        // через окно (10 с) старые замеры выпадают: снова первый замер
        tables.Metrics[100] = (0, TimeSpan.FromMilliseconds(2500), 0);
        tables.Metrics[200] = (1, TimeSpan.FromMilliseconds(50), 0);
        var third = sampler.Sample("s_1", 100, at.AddSeconds(9)); // 14 с: замер на 5-й секунде ещё в окне — прирост за ~9 с
        Assert.Equal(new int?[] { 1500, 10 }, third.Processes.Select(p => p.CpuMs).ToArray());

        tables.Metrics[100] = (0, TimeSpan.FromMilliseconds(3000), 0);
        var late = sampler.Sample("s_1", 100, at.AddSeconds(20)); // 25 с: окно опустело — снова первый замер
        Assert.Equal(new int?[] { null, null }, late.Processes.Select(p => p.CpuMs).ToArray());
    }

    private sealed class CountingMetrics : IProcessTable
    {
        private readonly Dictionary<int, int> _reads = [];

        public Dictionary<int, int> Reads => _reads;

        public List<ProcessRow> Rows { get; } = [];

        IReadOnlyList<ProcessRow> IProcessTable.Rows() => Rows;

        ProcessMetrics? IProcessTable.Metrics(int pid)
        {
            _reads[pid] = _reads.GetValueOrDefault(pid) + 1;
            return null;
        }

        public CountingMetrics Add(int pid, int parent, string name)
        {
            Rows.Add(new ProcessRow(pid, parent, name));
            return this;
        }
    }
}
