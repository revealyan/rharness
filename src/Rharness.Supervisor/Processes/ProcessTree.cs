namespace Rharness.Supervisor.Processes;

/// <summary>Процесс дерева с метриками на момент замера (null — ОС не дала: процесс ушёл или доступ закрыт).</summary>
public sealed record ProcessEntry(int Pid, int ParentPid, string Name, ProcessMetrics? Metrics);

/// <summary>
/// Дерево потомков процесса харнеса (панель «Процессы и порты», features 3.8): корень — pid харнеса, дальше вниз по
/// <c>th32ParentProcessID</c> (bash-команды, dev-серверы, git — дети и внуки). Родительство сверяется по времени старта:
/// ребёнок не старше родителя, иначе это чужой процесс, которому ОС отдала переиспользованный pid родителя.
/// </summary>
public static class ProcessTree
{
    /// <summary>Корень и все потомки в порядке обхода в ширину; пусто — корня нет в таблице (харнес уже умер).</summary>
    public static List<ProcessEntry> Descendants(IProcessTable table, int rootPid)
    {
        Dictionary<int, List<ProcessRow>> children = [];
        ProcessRow? root = null;
        foreach (var row in table.Rows())
        {
            if (row.Pid == rootPid)
            {
                root = row;
            }
            else if (row.ParentPid != row.Pid)
            {
                (children.TryGetValue(row.ParentPid, out var list) ? list : children[row.ParentPid] = []).Add(row);
            }
        }

        if (root is null)
        {
            return [];
        }

        // метрики читаем один раз на pid — и для сверки родительства, и для снимка
        Dictionary<int, ProcessMetrics?> metrics = [];
        HashSet<int> visited = [];
        List<ProcessEntry> entries = [];
        var queue = new Queue<ProcessRow>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            var row = queue.Dequeue();
            if (!visited.Add(row.Pid))
            {
                continue; // снимок перечислил pid дважды (процесс в момент смерти) — в дереве он один
            }

            var own = Read(metrics, table, row.Pid);
            entries.Add(new ProcessEntry(row.Pid, row.ParentPid, row.Name, own));
            if (!children.Remove(row.Pid, out var sons))
            {
                continue;
            }

            foreach (var son in sons)
            {
                var his = Read(metrics, table, son.Pid);
                if (own is { } parent && his is { } child && child.StartTime < parent.StartTime)
                {
                    continue; // pid родителя переиспользован: «ребёнок» старше родителя — чужой
                }

                queue.Enqueue(son);
            }
        }

        return entries;
    }

    private static ProcessMetrics? Read(Dictionary<int, ProcessMetrics?> cache, IProcessTable table, int pid)
    {
        if (!cache.TryGetValue(pid, out var metrics))
        {
            metrics = cache[pid] = table.Metrics(pid);
        }

        return metrics;
    }
}
