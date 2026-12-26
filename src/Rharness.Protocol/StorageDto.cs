namespace Rharness.Protocol;

/// <summary>
/// R0.8c — архив и хранение (features 4.39): наша база транскриптов (АДР-006) одним файлом. Статистика, чистка закрытых
/// сессий, экспорт JSONL, вакуум. Живые сессии не трогает ни один метод.
/// </summary>

/// <summary>Сколько строк сессий в базе: <c>live</c> — процесса ещё нет в памяти, но строка не закрыта; <c>closed</c> — закрыты через <c>session/close</c>; <c>exited</c> — умерли.</summary>
public sealed record StorageSessionsStats(int Live, int Closed, int Exited);

/// <summary><c>result</c> запроса <c>storage/stats</c>.</summary>
/// <param name="DbPath">Файл базы.</param>
/// <param name="DbSizeBytes">Размер файла базы плюс WAL.</param>
/// <param name="Sessions">Счётчики строк сессий.</param>
/// <param name="Events">Всего событий.</param>
/// <param name="OldestEventAt">Самое старое событие; null — база пуста.</param>
public sealed record StorageStatsResult(string DbPath, long DbSizeBytes, StorageSessionsStats Sessions, long Events, DateTime? OldestEventAt = null);

/// <summary><c>params</c> запроса <c>storage/prune</c>.</summary>
/// <param name="OlderThanDays">Удалить закрытые/умершие сессии, у которых последнее событие (или создание) старше N дней; 1–3650.</param>
/// <param name="DryRun">Только посчитать, ничего не удаляя.</param>
public sealed record StoragePruneParams(int OlderThanDays, bool DryRun = false);

/// <summary><c>result</c> запроса <c>storage/prune</c>: события удаляются каскадом (FK).</summary>
public sealed record StoragePruneResult(int DeletedSessions, long DeletedEvents, bool DryRun);

/// <summary><c>params</c> запроса <c>storage/export</c>.</summary>
public sealed record StorageExportParams(string SessionId);

/// <summary><c>result</c> запроса <c>storage/export</c>: файл <c>exports\&lt;id&gt;-&lt;дата&gt;.jsonl</c> в каталоге данных — строка сессии, затем события по <c>seq</c>
/// в том же конверте, что идёт в канал. Ошибки: <c>SESSION_NOT_FOUND</c>.</summary>
public sealed record StorageExportResult(string Path, int Events);

/// <summary><c>params</c> запроса <c>storage/clear</c>: удаляет всё, кроме живых сессий. <paramref name="Confirm"/> обязан быть <c>true</c> — иначе -32602.</summary>
public sealed record StorageClearParams(bool Confirm = false);

/// <summary><c>result</c> запроса <c>storage/clear</c>.</summary>
public sealed record StorageClearResult(int DeletedSessions, long DeletedEvents);
