using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>Строка дерева процессов панели «Процессы и порты» (features 3.8): глубина — отступ, имя · PID · CPU за окно · память.</summary>
public sealed class ProcessRowViewModel(ProcessInfo info, int depth) : ViewModelBase
{
    public int Pid { get; } = info.Pid;

    public int? ParentPid { get; } = info.ParentPid;

    public string Name { get; } = info.Name;

    /// <summary>Уровень в дереве: 0 — сам харнес, 1 — bash, 2 — обёртка команды…</summary>
    public int Depth { get; } = depth;

    /// <summary>CPU за окно 10 с: <c>cpuMs</c> — прирост процессорного времени, 1 % ядра = 100 мс за 10 с; один замер — «—».</summary>
    public string CpuText => info.CpuMs is { } ms ? Formatting.Decimal(ms / 100.0) + " %" : "—";

    public string MemoryText => info.WorkingSetMb is { } mb ? Formatting.Decimal(mb) + " МБ" : "—";

    public string StartedText => info.StartTime is { } at ? Formatting.Time(at) : "—";
}

/// <summary>Порт: протокол · адрес:порт · владелец; для TCP — ссылка <c>http://localhost:port/</c>.</summary>
public sealed class PortRowViewModel(PortInfo port) : ViewModelBase
{
    public string ProtocolText => port.Protocol == PortProtocol.Tcp ? "TCP" : "UDP";

    public string Address => port.Address;

    public int Port => port.Port;

    public int Pid => port.Pid;

    public string? Name => port.Name;

    public string Display => $"{Address}:{Port}";

    public bool IsLink => port.Protocol == PortProtocol.Tcp && Port > 0;

    public string Url => $"http://localhost:{Port}/";
}
