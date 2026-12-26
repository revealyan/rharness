using Rharness.Protocol;

namespace Rharness.Supervisor.Processes;

/// <summary>Строка таблицы процессов ОС (ToolHelp): pid, родитель по <c>th32ParentProcessID</c>, имя exe.</summary>
public sealed record ProcessRow(int Pid, int ParentPid, string Name);

/// <summary>Что ОС дала прочитать у процесса: время старта (ключ против переиспользования PID), процессорное время, рабочий набор.</summary>
public sealed record ProcessMetrics(DateTime StartTime, TimeSpan TotalCpu, long WorkingSetBytes);

/// <summary>Таблица процессов ОС — настоящий ToolHelp (SystemProcessTable) или подмена в тестах.</summary>
public interface IProcessTable
{
    /// <summary>Все процессы системы на момент вызова.</summary>
    IReadOnlyList<ProcessRow> Rows();

    /// <summary>Метрики процесса; null — процесс уже ушёл или доступ закрыт (системный процесс).</summary>
    ProcessMetrics? Metrics(int pid);
}

/// <summary>Слушающий порт и его владелец (<c>dwOwningPid</c>); у UDP каждая привязка — строка таблицы.</summary>
public sealed record PortRow(PortProtocol Protocol, string Address, int Port, int Pid);

/// <summary>Слушающие порты системы — IpHelper (SystemPortTable) или подмена в тестах.</summary>
public interface IPortTable
{
    IReadOnlyList<PortRow> Listening();
}
