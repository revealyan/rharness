using Microsoft.Data.Sqlite;

namespace Rharness.Supervisor.Storage;

/// <summary>
/// Проекты сайдбара и архив сессий (R0.3) — та же связь и тот же замок, что и сессии. Убранный проект не удаляется
/// (<c>archived_at</c>), тот же путь можно добавить снова; его сессии отвязываются (<c>project_id</c> → null).
/// </summary>
public sealed partial class SqliteSessionStore
{
    private const string SelectProject = "SELECT id, name, path, created_at, archived_at FROM projects";

    /// <inheritdoc />
    public IReadOnlyList<ProjectRecord> ListProjects() => Read(command =>
    {
        command.CommandText = SelectProject + " WHERE archived_at IS NULL ORDER BY created_at, id";
        using var reader = command.ExecuteReader();
        List<ProjectRecord> records = [];
        while (reader.Read())
        {
            records.Add(ReadProject(reader));
        }

        return records;
    });

    /// <inheritdoc />
    public ProjectRecord? FindProject(string projectId) => Read(command =>
    {
        command.CommandText = SelectProject + " WHERE id = @id";
        command.Parameters.AddWithValue("@id", projectId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadProject(reader) : null;
    });

    /// <inheritdoc />
    public ProjectRecord? FindProjectByPath(string path) => Read(command =>
    {
        command.CommandText = SelectProject + " WHERE path = @path COLLATE NOCASE";
        command.Parameters.AddWithValue("@path", ProjectRecord.NormalizePath(path));
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadProject(reader) : null;
    });

    /// <inheritdoc />
    public void SaveProject(ProjectRecord record) => Write(command =>
    {
        command.CommandText = """
            INSERT INTO projects (id, name, path, created_at, archived_at)
            VALUES (@id, @name, @path, @created, @archived)
            ON CONFLICT(id) DO UPDATE SET name = @name, path = @path, created_at = @created, archived_at = @archived
            """;
        command.Parameters.AddWithValue("@id", record.Id);
        command.Parameters.AddWithValue("@name", record.Name);
        command.Parameters.AddWithValue("@path", ProjectRecord.NormalizePath(record.Path));
        command.Parameters.AddWithValue("@created", DbFormat.Time(record.CreatedAt));
        command.Parameters.AddWithValue("@archived", record.ArchivedAt is { } at ? (object?)DbFormat.Time(at) : DBNull.Value);
        command.ExecuteNonQuery();
    });

    /// <inheritdoc />
    public void SetProjectName(string projectId, string name) => Write(command =>
    {
        command.CommandText = "UPDATE projects SET name = @name WHERE id = @id";
        command.Parameters.AddWithValue("@id", projectId);
        command.Parameters.AddWithValue("@name", name);
        command.ExecuteNonQuery();
    });

    /// <inheritdoc />
    public void RemoveProject(string projectId) => Write(command =>
    {
        command.CommandText = "UPDATE projects SET archived_at = @at WHERE id = @id AND archived_at IS NULL";
        command.Parameters.AddWithValue("@id", projectId);
        command.Parameters.AddWithValue("@at", DbFormat.Time(DateTime.UtcNow));
        command.ExecuteNonQuery();

        command.Parameters.Clear();
        command.CommandText = "UPDATE sessions SET project_id = NULL WHERE project_id = @id";
        command.Parameters.AddWithValue("@id", projectId);
        command.ExecuteNonQuery();
    });

    /// <inheritdoc />
    public void SetArchived(string sessionId, DateTime? archivedAt) => Write(command =>
    {
        command.CommandText = "UPDATE sessions SET archived_at = @at WHERE id = @id";
        command.Parameters.AddWithValue("@id", sessionId);
        command.Parameters.AddWithValue("@at", archivedAt is { } at ? (object?)DbFormat.Time(at) : DBNull.Value);
        command.ExecuteNonQuery();
    });

    private static ProjectRecord ReadProject(SqliteDataReader reader) => new(
        reader.GetString(0),
        reader.GetString(1),
        reader.GetString(2),
        DbFormat.Time(reader.GetString(3)),
        reader.GetStringOrNull(4) is { } archived ? DbFormat.Time(archived) : null);
}
