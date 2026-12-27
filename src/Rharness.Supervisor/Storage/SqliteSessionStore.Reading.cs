using Microsoft.Data.Sqlite;
using Rharness.Protocol;

namespace Rharness.Supervisor.Storage;

/// <summary>Чтения: строка по id, список (последние сверху), события по seq страницами.</summary>
public sealed partial class SqliteSessionStore
{
    private const string Select =
        "SELECT id, harness, account_id, project_path, title, model, permission_mode, state, created_at, last_event_at, harness_session_id, parent_session_id, exit_code, end_reason, source, archived_at, project_id, title_manual FROM sessions";

    /// <inheritdoc />
    public SessionRecord? Find(string sessionId) => Read(command =>
    {
        command.CommandText = Select + " WHERE id = @id";
        command.Parameters.AddWithValue("@id", sessionId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadRecord(reader) : null;
    });

    /// <inheritdoc />
    public IReadOnlyList<SessionRecord> List(bool includeArchived = false) => Read(command =>
    {
        command.CommandText = Select + (includeArchived ? string.Empty : " WHERE archived_at IS NULL")
            + " ORDER BY COALESCE(last_event_at, created_at) DESC, id";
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

    /// <summary>Строка в порядке колонок <see cref="Select"/>: время и enum — из camelCase строк, null — как null.</summary>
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
        reader.GetStringOrNull(13) is { } reason ? DbFormat.Parse<SessionEndReason>(reason) : null,
        reader.GetStringOrNull(15) is { } archived ? DbFormat.Time(archived) : null,
        reader.GetStringOrNull(16),
        reader.GetStringOrNull(14) is { } source ? DbFormat.Parse<SessionSource>(source) : null,
        !reader.IsDBNull(17) && reader.GetInt32(17) != 0);
}

internal static class ReaderExtensions
{
    public static string? GetStringOrNull(this SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
}
