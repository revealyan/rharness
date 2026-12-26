using System.Text;
using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Storage;

/// <summary>Счётчики базы: строки по состоянию, события всего, самое старое событие (null — база пуста).</summary>
public sealed record StorageCounts(int Live, int Closed, int Exited, long Events, DateTime? OldestEventAt);

/// <summary>Итог удаления: сколько строк сессий уцелело бы / удалено и сколько событий с ними (каскад).</summary>
public sealed record StorageDeletion(int Sessions, long Events);

/// <summary>
/// «Архив и хранение» (R0.8c, features 4.39): наша база транскриптов одним файлом — статистика (<c>storage/stats</c>),
/// чистка закрытых старше N дней (<c>prune</c>; живые не трогает), экспорт сессии в JSONL (<c>export</c>), вакуум
/// (<c>vacuum</c>), очистка всего, кроме живых (<c>clear</c>, с подтверждением). Ошибки параметров — <see cref="RpcException"/>
/// (-32602), неизвестная сессия — <c>SESSION_NOT_FOUND</c>. Собирается в composition root; в тестах — временный каталог.
/// </summary>
public sealed class StorageAdmin(SqliteSessionStore store, string dataDir, IFileSystem fileSystem)
{
    public const string ExportsDirectoryName = "exports";

    /// <summary><c>olderThanDays</c>: от 1 дня до 10 лет.</summary>
    public const int MinPruneDays = 1;

    public const int MaxPruneDays = 3650;

    public string ExportsDirectory => Path.Combine(dataDir, ExportsDirectoryName);

    public StorageStatsResult Stats()
    {
        var counts = store.CountAll();
        return new StorageStatsResult(
            store.DatabaseFile,
            DatabaseSize(store.DatabaseFile),
            new StorageSessionsStats(counts.Live, counts.Closed, counts.Exited),
            counts.Events,
            counts.OldestEventAt);
    }

    /// <summary><paramref name="now"/> — чтобы считать порог (в тестах задан).</summary>
    public StoragePruneResult Prune(StoragePruneParams parms, DateTime? now = null)
    {
        if (parms.OlderThanDays < MinPruneDays || parms.OlderThanDays > MaxPruneDays)
        {
            throw new RpcException(HostErrors.InvalidParams("olderThanDays", "outOfRange"));
        }

        var deleted = store.Prune((now ?? DateTime.UtcNow).AddDays(-parms.OlderThanDays), parms.DryRun);
        return new StoragePruneResult(deleted.Sessions, deleted.Events, parms.DryRun);
    }

    /// <summary>
    /// JSONL <c>exports\&lt;id&gt;-&lt;дата&gt;.jsonl</c> в каталоге данных: первая строка — <c>{"type":"session","exportedAt","session"}</c>
    /// (<see cref="SessionInfo"/> как в <c>session/list</c>), дальше — конверты событий ровно как в базе и канале, по <c>seq</c>.
    /// </summary>
    public StorageExportResult Export(string? sessionId, DateTime? now = null)
    {
        var id = SessionErrors.Require(sessionId, "sessionId");
        var record = store.Find(id) ?? throw SessionErrors.SessionNotFound(id);
        var events = store.Events(id, 0, int.MaxValue);
        var at = now ?? DateTime.UtcNow;
        var path = Path.Combine(ExportsDirectory, $"{record.Id}-{at:yyyy-MM-dd}.jsonl");

        fileSystem.CreateDirectory(ExportsDirectory);
        using (var stream = fileSystem.OpenWrite(path))
        {
            stream.Write(Encoding.UTF8.GetBytes(ExportText(record, events, at)));
        }

        return new StorageExportResult(path, events.Count);
    }

    public EmptyResult Vacuum()
    {
        store.Vacuum();
        return new EmptyResult();
    }

    public StorageClearResult Clear(StorageClearParams parms)
    {
        if (!parms.Confirm)
        {
            throw new RpcException(HostErrors.InvalidParams("confirm", "notConfirmed"));
        }

        var deleted = store.Clear();
        return new StorageClearResult(deleted.Sessions, deleted.Events);
    }

    /// <summary>Текст файла экспорта: строка сессии, затем события по seq — каждый конверт одной строкой.</summary>
    public static string ExportText(SessionRecord record, IReadOnlyList<StoredEvent> events, DateTime exportedAt)
    {
        var session = new SessionInfo(
            record.Id, record.Harness, record.AccountId, record.ProjectPath, record.Model, record.State, null, record.LastEventAt,
            WaitingForApproval: false, record.CreatedAt, record.Title, record.ParentId, record.EndReason, Archived: false, ProjectId: null, Source: record.Source ?? SessionSource.Live);
        var builder = new StringBuilder(256 + events.Count * 128);
        builder.Append("{\"type\":\"session\",\"exportedAt\":\"");
        builder.Append(DbFormat.Time(exportedAt));
        builder.Append("\",\"session\":");
        builder.Append(JsonSerializer.Serialize(session, ProtocolJson.Wire.SessionInfo));
        builder.Append("}\n");
        foreach (var evt in events)
        {
            builder.Append(evt.Json).Append('\n');
        }

        return builder.ToString();
    }

    /// <summary>Файл базы плюс WAL-журнал рядом (пока не прошла контрольная точка, данные живут там).</summary>
    public static long DatabaseSize(string databaseFile) =>
        new[] { databaseFile, databaseFile + "-wal" }.Where(static file => File.Exists(file)).Sum(static file => new FileInfo(file).Length);
}
