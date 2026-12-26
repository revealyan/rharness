using System.Text.Json;
using Microsoft.Data.Sqlite;
using Rharness.Protocol;

namespace Rharness.Supervisor.Storage;

/// <summary>
/// Записи импорта чужих сессий (R0.3b, блок Sessions → Storage): строка с <c>source = imported</c> и её события — одной
/// транзакцией, «забыть» — удалить строку и события (каскад), какие id харнеса уже импортированы. Читает эти строки
/// обычный <see cref="ISessionStore"/> (<c>session/list</c>, <c>history</c>, <c>resume</c>).
/// </summary>
public interface IForeignSessionStore
{
    /// <summary>Импортированная строка (<see cref="SessionRecord.Source"/> = <c>imported</c>) и события с <c>seq</c> с 1; повторный импорт того же id заменяет прежний.</summary>
    void Import(SessionRecord record, IReadOnlyList<SessionEvent> events);

    /// <summary>Удалить импортированную строку и её события; false — строки нет или она не импортированная.</summary>
    bool Forget(string sessionId);

    /// <summary><c>harness_session_id</c> уже импортированных сессий харнеса — чтобы список чужих помечал <c>imported: true</c>.</summary>
    IReadOnlySet<string> ImportedHarnessIds(string harness);
}

public sealed partial class SqliteSessionStore
{
    /// <inheritdoc />
    void IForeignSessionStore.Import(SessionRecord record, IReadOnlyList<SessionEvent> events) => Write(command =>
    {
        // прежний импорт этого id харнеса уходит (события — каскадом, foreign_keys=ON): у нас одна строка на чужую сессию
        command.CommandText = "DELETE FROM sessions WHERE source = @imported AND harness_session_id = @harnessId";
        command.Parameters.AddWithValue("@imported", DbFormat.Name(SessionSource.Imported));
        command.Parameters.AddWithValue("@harnessId", record.HarnessSessionId);
        command.ExecuteNonQuery();

        command.Parameters.Clear();
        command.CommandText = """
            INSERT INTO sessions (id, harness, account_id, project_path, title, model, permission_mode, state,
                                  created_at, last_event_at, harness_session_id, parent_session_id, exit_code, end_reason, source)
            VALUES (@id, @harness, @account, @project, @title, @model, @permission, @state,
                    @created, @last, @harnessId, @parent, @exit, @endReason, @source)
            """;
        command.Parameters.AddWithValue("@id", record.Id);
        command.Parameters.AddWithValue("@harness", record.Harness);
        command.Parameters.AddWithValue("@account", record.AccountId);
        command.Parameters.AddWithValue("@project", record.ProjectPath);
        command.Parameters.AddWithValue("@title", (object?)record.Title ?? DBNull.Value);
        command.Parameters.AddWithValue("@model", (object?)record.Model ?? DBNull.Value);
        command.Parameters.AddWithValue("@permission", record.PermissionMode is { } mode ? (object?)DbFormat.Name(mode) : DBNull.Value);
        command.Parameters.AddWithValue("@state", DbFormat.Name(record.State));
        command.Parameters.AddWithValue("@created", DbFormat.Time(record.CreatedAt));
        command.Parameters.AddWithValue("@last", record.LastEventAt is { } last ? (object?)DbFormat.Time(last) : DBNull.Value);
        command.Parameters.AddWithValue("@harnessId", (object?)record.HarnessSessionId ?? DBNull.Value);
        command.Parameters.AddWithValue("@parent", (object?)record.ParentId ?? DBNull.Value);
        command.Parameters.AddWithValue("@exit", (object?)record.ExitCode ?? DBNull.Value);
        command.Parameters.AddWithValue("@endReason", record.EndReason is { } reason ? (object?)DbFormat.Name(reason) : DBNull.Value);
        command.Parameters.AddWithValue("@source", DbFormat.Name(record.Source ?? SessionSource.Imported));
        command.ExecuteNonQuery();

        command.Parameters.Clear();
        command.CommandText = "INSERT INTO events (session_id, seq, at, kind, json) VALUES (@id, @seq, @at, @kind, @json)";
        command.Parameters.AddWithValue("@id", record.Id);
        var seq = command.Parameters.Add("@seq", SqliteType.Integer);
        var at = command.Parameters.Add("@at", SqliteType.Text);
        var kind = command.Parameters.Add("@kind", SqliteType.Text);
        var json = command.Parameters.Add("@json", SqliteType.Text);
        foreach (var evt in events)
        {
            seq.Value = evt.Seq;
            at.Value = DbFormat.Time(evt.At);
            kind.Value = evt.Kind;
            json.Value = JsonSerializer.SerializeToElement(evt, ProtocolJson.Wire.SessionEvent).GetRawText();
            command.ExecuteNonQuery();
        }
    });

    /// <inheritdoc />
    bool IForeignSessionStore.Forget(string sessionId) => Write(command =>
    {
        command.CommandText = "DELETE FROM sessions WHERE id = @id AND source = @imported";
        command.Parameters.AddWithValue("@id", sessionId);
        command.Parameters.AddWithValue("@imported", DbFormat.Name(SessionSource.Imported));
        return command.ExecuteNonQuery() > 0;
    });

    /// <inheritdoc />
    IReadOnlySet<string> IForeignSessionStore.ImportedHarnessIds(string harness) => Read(command =>
    {
        command.CommandText = "SELECT harness_session_id FROM sessions WHERE source = @imported AND harness = @harness AND harness_session_id IS NOT NULL";
        command.Parameters.AddWithValue("@imported", DbFormat.Name(SessionSource.Imported));
        command.Parameters.AddWithValue("@harness", harness);
        using var reader = command.ExecuteReader();
        HashSet<string> ids = new(StringComparer.Ordinal);
        while (reader.Read())
        {
            ids.Add(reader.GetString(0));
        }

        return ids;
    });

    /// <summary>Запись под замком с результатом: для «забыть» нужно число удалённых строк.</summary>
    private T Write<T>(Func<SqliteCommand, T> action)
    {
        lock (_gate)
        {
            using var transaction = _connection.BeginTransaction();
            using var command = _connection.CreateCommand();
            command.Transaction = transaction;
            var result = action(command);
            transaction.Commit();
            return result;
        }
    }
}
