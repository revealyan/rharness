using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Storage;

namespace Rharness.Supervisor.Mcp;

/// <summary>Строка реестра: спецификация без секретов (<see cref="Spec"/>), секреты — в <see cref="McpSecrets"/> под <see cref="Id"/>.</summary>
public sealed record McpServerRecord(string Id, string Name, McpSpecDocument Spec, bool Enabled, DateTime CreatedAt);

/// <summary>
/// Свой реестр MCP-серверов — таблица <c>mcp_servers</c> (схема 14) в общей базе данных. Своя связь с тем же файлом
/// (WAL допускает несколько читателей и писателя по очереди), запись под замком; миграции идемпотентны —
/// <see cref="StorageSchema.Migrate"/> ничего не делает, если база уже актуальна.
/// </summary>
public sealed class McpServerStore : IDisposable
{
    private readonly SqliteConnection connection;

    private readonly object gate = new();

    private McpServerStore(SqliteConnection connection) => this.connection = connection;

    public static McpServerStore Open(IPathProvider paths)
    {
        Directory.CreateDirectory(paths.Root);
        var file = Path.Combine(paths.Root, SqliteSessionStore.DatabaseFileName);
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false, DefaultTimeout = 5 }.ToString());
        connection.Open();
        try
        {
            Execute(connection, null, "PRAGMA journal_mode=WAL");
            Execute(connection, null, "PRAGMA synchronous=NORMAL");
            var version = Convert.ToInt32(Execute(connection, null, "PRAGMA user_version"), CultureInfo.InvariantCulture);
            StorageSchema.Migrate(version, statement => Execute(connection, null, statement));
            return new McpServerStore(connection);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    public IReadOnlyList<McpServerRecord> List()
    {
        lock (gate)
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT {Columns} FROM {StorageSchema.McpServersTable} ORDER BY created_at, id";
            using var reader = command.ExecuteReader();
            List<McpServerRecord> records = [];
            while (reader.Read())
            {
                records.Add(Read(reader));
            }

            return records;
        }
    }

    public McpServerRecord? Get(string id) => Query("id", id);

    public McpServerRecord? FindByName(string name) => Query("name", name);

    public bool HasEnabled() => Scalar($"SELECT COUNT(*) FROM {StorageSchema.McpServersTable} WHERE enabled = 1") > 0;

    public void Add(McpServerRecord record) => Write(
        $"INSERT INTO {StorageSchema.McpServersTable} (id, name, spec, enabled, created_at) VALUES ($id, $name, $spec, $enabled, $createdAt)",
        record);

    public void Update(McpServerRecord record) => Write(
        $"UPDATE {StorageSchema.McpServersTable} SET name = $name, spec = $spec WHERE id = $id",
        record);

    public void SetEnabled(string id, bool enabled)
    {
        lock (gate)
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"UPDATE {StorageSchema.McpServersTable} SET enabled = $enabled WHERE id = $id";
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$enabled", enabled ? 1 : 0);
            command.ExecuteNonQuery();
        }
    }

    public void Remove(string id)
    {
        lock (gate)
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"DELETE FROM {StorageSchema.McpServersTable} WHERE id = $id";
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
    }

    public void Dispose() => connection.Dispose();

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

    private static object? Execute(SqliteConnection connection, SqliteTransaction? transaction, string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}
