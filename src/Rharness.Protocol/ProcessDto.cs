namespace Rharness.Protocol;

/// <summary>Протокол слушающего порта.</summary>
public enum PortProtocol { Tcp, Udp }

/// <summary>
/// Процесс дерева одной сессии (панель «Процессы и порты», features 3.8): сам харнес и все его потомки —
/// bash-команды, dev-серверы, git. Дерево строится по <see cref="ParentPid"/>; корень — процесс, чьего родителя
/// в списке нет. Родительство сверяется по <see cref="StartTime"/> (PID переиспользуются).
/// </summary>
/// <param name="ParentPid">PID родителя по данным ОС (может быть вне списка — у корня это супервизор).</param>
/// <param name="Name">Имя исполняемого файла (<c>node.exe</c>, <c>ping.exe</c>).</param>
/// <param name="SessionId">Чья это сессия — в <c>process/list</c> без фильтра процессы нескольких сессий одним списком.</param>
/// <param name="StartTime">Когда процесс запущен (UTC); null — ОС не дала (процесс уже умер).</param>
/// <param name="CpuMs">Прирост процессорного времени за окно 10 с по двум замерам (первый замер — null); null — один замер.</param>
/// <param name="WorkingSetMb">Рабочий набор в МБ на момент замера; null — процесс уже умер.</param>
public sealed record ProcessInfo(
    int Pid,
    int? ParentPid,
    string Name,
    string SessionId,
    DateTime? StartTime = null,
    int? CpuMs = null,
    double? WorkingSetMb = null);

/// <summary>Слушающий порт, чей владелец — процесс из дерева сессии.</summary>
/// <param name="Address">Локальный адрес, на котором слушают (<c>0.0.0.0</c>, <c>127.0.0.1</c>, <c>::</c>).</param>
/// <param name="Name">Имя процесса-владельца, если он ещё жив; null — процесс уже ушёл.</param>
public sealed record PortInfo(PortProtocol Protocol, string Address, int Port, int Pid, string SessionId, string? Name = null);

/// <summary><c>params</c> <c>process/list</c> / <c>ports/list</c>: без <c>sessionId</c> — все живые сессии.</summary>
public sealed record SessionFilterParams(string? SessionId = null);

/// <summary><c>result</c> <c>process/list</c>: плоский список — дерево строит оболочка.</summary>
public sealed record ProcessListResult(ProcessInfo[] Processes);

/// <summary><c>result</c> <c>ports/list</c>.</summary>
public sealed record PortsListResult(PortInfo[] Ports);

/// <summary><c>params</c> <c>process/watch</c>: снимать дерево и порты сессии каждые <see cref="IntervalMs"/> (минимум 1000; null — 2000).</summary>
public sealed record ProcessWatchParams(string SessionId, int? IntervalMs = null);

/// <summary><c>params</c> <c>process/unwatch</c>.</summary>
public sealed record ProcessUnwatchParams(string SessionId);

/// <summary>Уведомление <c>process/snapshot</c>: очередной снимок по подписке <c>process/watch</c>.</summary>
public sealed record ProcessSnapshotNotification(string SessionId, DateTime At, ProcessInfo[] Processes, PortInfo[] Ports);
