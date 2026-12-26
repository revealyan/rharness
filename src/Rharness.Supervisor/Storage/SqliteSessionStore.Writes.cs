using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Supervisor.Storage;

/// <summary>Записи: строка сессии (upsert по id), имя, событие насоса вместе с состоянием строки.</summary>
public sealed partial class SqliteSessionStore
{
    /// <inheritdoc />
    public void Save(SessionRecord record) => Write(command =>
    {
        command.CommandText = """
            INSERT INTO sessions (id, harness, account_id, project_path, title, model, permission_mode, state,
                                  created_at, last_event_at, harness_session_id, parent_session_id, exit_code, end_reason,
                                  source, archived_at, project_id, title_manual)
            VALUES (@id, @harness, @account, @project, @title, @model, @permission, @state,
                    @created, @last, @harnessId, @parent, @exit, @endReason, @source, @archived, @projectId, @titleManual)
            ON CONFLICT(id) DO UPDATE SET
                title = @title, model = @model, permission_mode = @permission, state = @state,
                last_event_at = @last, harness_session_id = @harnessId, parent_session_id = @parent,
                exit_code = @exit, end_reason = @endReason, source = @source, archived_at = @archived, project_id = @projectId,
                title_manual = @titleManual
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
        command.Parameters.AddWithValue("@last", record.LastEventAt is { } last ? DbFormat.Time(last) : DBNull.Value);
        command.Parameters.AddWithValue("@harnessId", (object?)record.HarnessSessionId ?? DBNull.Value);
        command.Parameters.AddWithValue("@parent", (object?)record.ParentId ?? DBNull.Value);
        command.Parameters.AddWithValue("@exit", (object?)record.ExitCode ?? DBNull.Value);
        command.Parameters.AddWithValue("@endReason", record.EndReason is { } reason ? (object?)DbFormat.Name(reason) : DBNull.Value);
        command.Parameters.AddWithValue("@source", record.Source is { } source ? (object?)DbFormat.Name(source) : DBNull.Value);
        command.Parameters.AddWithValue("@archived", record.ArchivedAt is { } archived ? (object?)DbFormat.Time(archived) : DBNull.Value);
        command.Parameters.AddWithValue("@projectId", (object?)record.ProjectId ?? DBNull.Value);
        command.Parameters.AddWithValue("@titleManual", record.TitleManual ? 1 : 0);
        command.ExecuteNonQuery();
    });

    /// <inheritdoc />
    public void SetTitle(string sessionId, string title, bool manual = false) => Write(command =>
    {
        command.CommandText = "UPDATE sessions SET title = @title, title_manual = @manual WHERE id = @id";
        command.Parameters.AddWithValue("@id", sessionId);
        command.Parameters.AddWithValue("@title", title);
        command.Parameters.AddWithValue("@manual", manual ? 1 : 0);
        command.ExecuteNonQuery();
    });

    /// <inheritdoc />
    public void Append(string sessionId, SessionEvent evt, SessionState state, int? exitCode = null) => Write(command =>
    {
        var json = JsonSerializer.SerializeToElement(evt, ProtocolJson.Wire.SessionEvent).GetRawText();
        command.CommandText = "INSERT INTO events (session_id, seq, at, kind, json) VALUES (@id, @seq, @at, @kind, @json)";
        command.Parameters.AddWithValue("@id", sessionId);
        command.Parameters.AddWithValue("@seq", evt.Seq);
        command.Parameters.AddWithValue("@at", DbFormat.Time(evt.At));
        command.Parameters.AddWithValue("@kind", evt.Kind);
        command.Parameters.AddWithValue("@json", json);
        command.ExecuteNonQuery();

        // причина конца — из sessionEnd; код выхода и состояние — из processState exited; до них трогаем только время
        command.Parameters.Clear();
        command.CommandText = """
            UPDATE sessions SET last_event_at = @at, state = @state,
                                exit_code = COALESCE(@exit, exit_code), end_reason = COALESCE(@endReason, end_reason)
            WHERE id = @id
            """;
        command.Parameters.AddWithValue("@id", sessionId);
        command.Parameters.AddWithValue("@at", DbFormat.Time(evt.At));
        command.Parameters.AddWithValue("@state", DbFormat.Name(state));
        command.Parameters.AddWithValue("@exit", (object?)exitCode ?? DBNull.Value);
        command.Parameters.AddWithValue("@endReason", evt is SessionEndEvent end ? (object?)DbFormat.Name(end.Reason) : DBNull.Value);
        command.ExecuteNonQuery();
    });
}
