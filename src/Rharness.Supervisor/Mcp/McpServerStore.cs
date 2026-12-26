using System.Globalization;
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
/// <see cref="StorageSchema.Migrate"/> ничего не делает, если база уже актуальна. SQL — <c>McpServerStore.Sql.cs</c>.
/// </summary>
public sealed partial class McpServerStore : IDisposable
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
            Execute(connection, "PRAGMA journal_mode=WAL");
            Execute(connection, "PRAGMA synchronous=NORMAL");
            var version = Convert.ToInt32(Execute(connection, "PRAGMA user_version"), CultureInfo.InvariantCulture);
            StorageSchema.Migrate(version, statement => Execute(connection, statement));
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
}
