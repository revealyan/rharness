using System.Globalization;
using Microsoft.Data.Sqlite;
using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Storage;

/// <summary>
/// Хранилище на SQLite (АДР-006): один файл <c>rharness.db</c> в каталоге данных (<see cref="IPathProvider.Root"/>),
/// одна связь на всё время жизни, все операции — под одним замком: пишут насос событий и обработчики методов,
/// читают список и история; нагрузка мизерная, ждать замка никому не приходится.
/// ? решение дочки: <c>journal_mode=WAL</c> + <c>synchronous=NORMAL</c> — коммит не делает fsync на каждом событии
/// (стрим дельт — десятки событий в секунду); потерять последние транзакции можно только с падением ОС, не процесса.
/// </summary>
public sealed partial class SqliteSessionStore : ISessionStore, IDisposable
{
    public const string DatabaseFileName = "rharness.db";

    private readonly object _gate = new();
    private readonly SqliteConnection _connection;

    private SqliteSessionStore(SqliteConnection connection) => _connection = connection;

    /// <summary>Путь к файлу базы — для лога и живых проб.</summary>
    public string DatabaseFile => _connection.DataSource;

    /// <summary>Открывает (создаёт) базу в <paramref name="paths"/>.Root, применяет схему; при любой неудаче связь закрыта.</summary>
    public static SqliteSessionStore Open(IPathProvider paths)
    {
        Directory.CreateDirectory(paths.Root);
        var file = Path.Combine(paths.Root, DatabaseFileName);
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        connection.Open();
        try
        {
            Execute(connection, null, "PRAGMA journal_mode=WAL");
            Execute(connection, null, "PRAGMA synchronous=NORMAL");
            Execute(connection, null, "PRAGMA foreign_keys=ON");
            var version = Convert.ToInt32(Execute(connection, null, "PRAGMA user_version"), CultureInfo.InvariantCulture);
            StorageSchema.Migrate(version, statement => Execute(connection, null, statement));
            return new SqliteSessionStore(connection);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _connection.Dispose();
        }
    }

    /// <inheritdoc />
    public void MarkAllExited() => Write(command =>
    {
        // процесс харнеса убит вместе с супервизором (Job Object) — причины в событиях нет, честно пишем processExited
        command.CommandText = """
            UPDATE sessions SET state = @exited, end_reason = COALESCE(end_reason, @reason)
            WHERE state <> @exited
            """;
        command.Parameters.AddWithValue("@exited", DbFormat.Name(SessionState.Exited));
        command.Parameters.AddWithValue("@reason", DbFormat.Name(SessionEndReason.ProcessExited));
        command.ExecuteNonQuery();
    });

    /// <inheritdoc />
    public SessionRecord? Find(string sessionId) => Read(command =>
    {
        command.CommandText = Select + " WHERE id = @id";
        command.Parameters.AddWithValue("@id", sessionId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadRecord(reader) : null;
    });

    /// <inheritdoc />
    public IReadOnlyList<SessionRecord> List() => Read(command =>
    {
        command.CommandText = Select + " ORDER BY COALESCE(last_event_at, created_at) DESC, id";
        using var reader = command.ExecuteReader();
        List<SessionRecord> records = [];
        while (reader.Read())
        {
            records.Add(ReadRecord(reader));
        }

        return records;
    });

    /// <inheritdoc />
    public IReadOnlyList<StoredEvent> Events(string sessionId, long afterSeq, int limit) => Read(command =>
    {
        command.CommandText = "SELECT seq, at, kind, json FROM events WHERE session_id = @id AND seq > @after ORDER BY seq LIMIT @limit";
        command.Parameters.AddWithValue("@id", sessionId);
        command.Parameters.AddWithValue("@after", afterSeq);
        command.Parameters.AddWithValue("@limit", limit);
        using var reader = command.ExecuteReader();
        List<StoredEvent> events = [];
        while (reader.Read())
        {
            events.Add(new StoredEvent(sessionId, reader.GetInt64(0), DbFormat.Time(reader.GetString(1)), reader.GetString(2), reader.GetString(3)));
        }

        return events;
    });

    private const string Select = "SELECT id, harness, account_id, project_path, title, model, permission_mode, state, created_at, last_event_at, harness_session_id, parent_session_id, exit_code, end_reason FROM sessions";

    private static SessionRecord ReadRecord(SqliteDataReader reader) => new(
        reader.GetString(0),
        reader.GetString(1),
        reader.GetString(2),
        reader.GetString(3),
        DbFormat.Parse<SessionState>(reader.GetString(7)),
        DbFormat.Time(reader.GetString(8)),
        reader.GetStringOrNull(4),
        reader.GetStringOrNull(5),
        reader.GetStringOrNull(6) is { } mode ? DbFormat.Parse<PermissionMode>(mode) : null,
        reader.GetStringOrNull(9) is { } last ? DbFormat.Time(last) : null,
        reader.GetStringOrNull(10),
        reader.GetStringOrNull(11),
        reader.IsDBNull(12) ? null : reader.GetInt32(12),
        reader.GetStringOrNull(13) is { } reason ? DbFormat.Parse<SessionEndReason>(reason) : null);

    /// <summary>Чтение под замком: команда одноразовая, параметры — у вызывающего.</summary>
    private T Read<T>(Func<SqliteCommand, T> query)
    {
        lock (_gate)
        {
            using var command = _connection.CreateCommand();
            return query(command);
        }
    }

    /// <summary>Запись под замком одной транзакцией: событие и состояние строки сессии меняются вместе.</summary>
    private void Write(Action<SqliteCommand> action)
    {
        lock (_gate)
        {
            using var transaction = _connection.BeginTransaction();
            using var command = _connection.CreateCommand();
            command.Transaction = transaction;
            action(command);
            transaction.Commit();
        }
    }

    private static object? Execute(SqliteConnection connection, SqliteTransaction? transaction, string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}

internal static class ReaderExtensions
{
    public static string? GetStringOrNull(this SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
}
