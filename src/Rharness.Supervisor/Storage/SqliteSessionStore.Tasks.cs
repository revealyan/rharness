using Microsoft.Data.Sqlite;
using Rharness.Protocol;
using TaskStatus = Rharness.Protocol.TaskStatus;

namespace Rharness.Supervisor.Storage;

/// <summary>Задачи стикера (features 3.4): таблица <c>session_tasks</c> перезаписывается целиком — список мал, а приходит всегда весь.</summary>
public sealed partial class SqliteSessionStore
{
    private const string SelectTasks =
        "SELECT id, content, active_form, status, updated_at, source FROM session_tasks WHERE session_id = @id ORDER BY position";

    /// <inheritdoc />
    public void SaveTasks(string sessionId, IReadOnlyList<SessionTask> tasks, TaskSource source, DateTime? updatedAt) => Write(command =>
    {
        command.CommandText = "DELETE FROM session_tasks WHERE session_id = @id";
        command.Parameters.AddWithValue("@id", sessionId);
        command.ExecuteNonQuery();

        // updatedAt списка не храним: он равен max(updated_at) строк и восстанавливается при чтении
        command.CommandText =
            "INSERT INTO session_tasks (session_id, position, id, content, active_form, status, updated_at, source) VALUES (@id, @pos, @task, @content, @form, @status, @at, @source)";
        var position = command.Parameters.Add("@pos", SqliteType.Integer);
        var id = command.Parameters.Add("@task", SqliteType.Text);
        var content = command.Parameters.Add("@content", SqliteType.Text);
        var form = command.Parameters.Add("@form", SqliteType.Text);
        var status = command.Parameters.Add("@status", SqliteType.Text);
        var at = command.Parameters.Add("@at", SqliteType.Text);
        command.Parameters.AddWithValue("@source", DbFormat.Name(source));
        for (var index = 0; index < tasks.Count; index++)
        {
            var task = tasks[index];
            position.Value = index;
            id.Value = task.Id;
            content.Value = task.Content;
            form.Value = (object?)task.ActiveForm ?? DBNull.Value;
            status.Value = DbFormat.Name(task.Status);
            at.Value = DbFormat.Time(task.UpdatedAt);
            command.ExecuteNonQuery();
        }
    });

    /// <inheritdoc />
    public SessionTasksState LoadTasks(string sessionId) => Read(command =>
    {
        command.CommandText = SelectTasks;
        command.Parameters.AddWithValue("@id", sessionId);
        using var reader = command.ExecuteReader();
        List<SessionTask> tasks = [];
        TaskSource? source = null;
        DateTime? updatedAt = null;
        while (reader.Read())
        {
            var changedAt = DbFormat.Time(reader.GetString(4));
            tasks.Add(new SessionTask(
                reader.GetString(0), reader.GetString(1), DbFormat.Parse<TaskStatus>(reader.GetString(3)), changedAt, reader.GetStringOrNull(2)));
            source ??= DbFormat.Parse<TaskSource>(reader.GetString(5));
            if (updatedAt is null || changedAt > updatedAt)
            {
                updatedAt = changedAt;
            }
        }

        return new SessionTasksState(tasks, source, updatedAt);
    });
}
