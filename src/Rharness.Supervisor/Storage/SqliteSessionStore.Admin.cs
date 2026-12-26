using Microsoft.Data.Sqlite;
using Rharness.Protocol;

namespace Rharness.Supervisor.Storage;

/// <summary>
/// Администрирование базы (R0.8c, <c>storage/*</c>): счётчики для статистики, чистка закрытых старше N дней
/// (<c>prune</c>), всё кроме живых (<c>clear</c>), вакуум. Отбор — только по <c>state</c> и времени последнего события
/// (<c>COALESCE(last_event_at, created_at)</c>, ISO-строки сравниваются как строки); колонки других релизов не нужны.
/// События уходят каскадом (<c>foreign_keys=ON</c>), их число считаем до удаления. Всё — под общим замком хранилища.
/// </summary>
public sealed partial class SqliteSessionStore
{
    private const string ClosedRows = "state = @exited AND COALESCE(last_event_at, created_at) < @cutoff";

    /// <summary>Очистка удаляет всё закрытое и умершее; живые строки (процесс ещё может идти) остаются.</summary>
    private const string NotLiveRows = "state = @exited";

    /// <summary>
    /// Строки сессий по состоянию (live — не exited; closed — exited с причиной closed; exited — умершие, в том числе
    /// импортированные без причины) и события: сколько всего и самое старое.
    /// </summary>
    public StorageCounts CountAll() => Read(command =>
    {
        command.CommandText = """
            SELECT
                COALESCE(SUM(CASE WHEN state <> @exited THEN 1 ELSE 0 END), 0),
                COALESCE(SUM(CASE WHEN state = @exited AND end_reason = @closed THEN 1 ELSE 0 END), 0),
                COALESCE(SUM(CASE WHEN state = @exited AND end_reason IS NOT @closed THEN 1 ELSE 0 END), 0),
                (SELECT COUNT(*) FROM events),
                (SELECT MIN(at) FROM events)
            FROM sessions
            """;
        command.Parameters.AddWithValue("@exited", DbFormat.Name(SessionState.Exited));
        command.Parameters.AddWithValue("@closed", DbFormat.Name(SessionEndReason.Closed));
        using var reader = command.ExecuteReader();
        reader.Read();
        return new StorageCounts(
            Convert.ToInt32(reader.GetInt64(0), System.Globalization.CultureInfo.InvariantCulture),
            Convert.ToInt32(reader.GetInt64(1), System.Globalization.CultureInfo.InvariantCulture),
            Convert.ToInt32(reader.GetInt64(2), System.Globalization.CultureInfo.InvariantCulture),
            reader.GetInt64(3),
            reader.IsDBNull(4) ? null : DbFormat.Time(reader.GetString(4)));
    });

    /// <summary>Удалить закрытые/умершие строки, у которых последнее событие (или создание) старше <paramref name="cutoff"/>; <paramref name="dryRun"/> — только посчитать.</summary>
    public StorageDeletion Prune(DateTime cutoff, bool dryRun) => Write(command =>
    {
        command.Parameters.AddWithValue("@exited", DbFormat.Name(SessionState.Exited));
        command.Parameters.AddWithValue("@cutoff", DbFormat.Time(cutoff));
        return Delete(command, ClosedRows, dryRun);
    });

    /// <summary>Удалить всё, кроме живых строк (процесс ещё может идти); <paramref name="dryRun"/> — только посчитать.</summary>
    public StorageDeletion Clear(bool dryRun = false) => Write(command =>
    {
        command.Parameters.AddWithValue("@exited", DbFormat.Name(SessionState.Exited));
        return Delete(command, NotLiveRows, dryRun);
    });

    /// <summary><c>VACUUM</c> — перестроить файл после удалений; вне транзакции, под замком.</summary>
    public void Vacuum()
    {
        lock (_gate)
        {
            Execute(_connection, null, "VACUUM");
        }
    }

    /// <summary>События строк под условием → их число; затем сами строки (каскад заберёт события).</summary>
    private static StorageDeletion Delete(SqliteCommand command, string where, bool dryRun)
    {
        command.CommandText = "SELECT COUNT(*) FROM events WHERE session_id IN (SELECT id FROM sessions WHERE " + where + ")";
        var events = Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);

        command.CommandText = "SELECT COUNT(*) FROM sessions WHERE " + where;
        var rows = Convert.ToInt32(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
        if (!dryRun)
        {
            command.CommandText = "DELETE FROM sessions WHERE " + where;
            rows = command.ExecuteNonQuery();
        }

        return new StorageDeletion(rows, events);
    }
}
