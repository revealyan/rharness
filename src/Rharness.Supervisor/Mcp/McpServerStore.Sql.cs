using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Rharness.Protocol;
using Rharness.Supervisor.Storage;

namespace Rharness.Supervisor.Mcp;

/// <summary>SQL хранилища реестра MCP: чтение строк, скаляры, запись под замком; время — UTC ISO-8601 («O»), enabled — 0/1.</summary>
public sealed partial class McpServerStore
{
    private const string Columns = "id, name, spec, enabled, created_at";

    private McpServerRecord? Query(string column, string value)
    {
        lock (gate)
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT {Columns} FROM {StorageSchema.McpServersTable} WHERE {column} = $value";
            command.Parameters.AddWithValue("$value", value);
            using var reader = command.ExecuteReader();
            return reader.Read() ? Read(reader) : null;
        }
    }

    private long Scalar(string sql)
    {
        lock (gate)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        }
    }

    private void Write(string sql, McpServerRecord record)
    {
        lock (gate)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Parameters.AddWithValue("$id", record.Id);
            command.Parameters.AddWithValue("$name", record.Name);
            command.Parameters.AddWithValue("$spec", JsonSerializer.Serialize(record.Spec, McpJson.Files.McpSpecDocument));
            command.Parameters.AddWithValue("$enabled", record.Enabled ? 1 : 0);
            command.Parameters.AddWithValue("$createdAt", record.CreatedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
            command.ExecuteNonQuery();
        }
    }

    private static McpServerRecord Read(SqliteDataReader reader) => new(
        reader.GetString(0),
        reader.GetString(1),
        JsonSerializer.Deserialize(reader.GetString(2), McpJson.Files.McpSpecDocument)!,
        reader.GetInt64(3) != 0,
        DateTime.Parse(reader.GetString(4), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal));

    private static object? Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}
