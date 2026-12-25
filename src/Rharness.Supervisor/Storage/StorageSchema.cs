namespace Rharness.Supervisor.Storage;

/// <summary>
/// Схема базы (docs/protocol.md, раздел 10) и её версии. Миграции — <c>CREATE TABLE IF NOT EXISTS</c>: номер схемы
/// лежит в <c>PRAGMA user_version</c>; 0 → создаём текущую, своя → ничего, больше своей → база от более новой
/// сборки, читать её нельзя (откат программы по Velopack сохранит файл, но работать с ним не будет).
/// </summary>
public static class StorageSchema
{
    public const int CurrentVersion = 1;

    public const string SessionsTable = "sessions";

    public const string EventsTable = "events";

    public static readonly string[] CreateStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS sessions (
            id TEXT PRIMARY KEY,
            harness TEXT NOT NULL,
            account_id TEXT NOT NULL,
            project_path TEXT NOT NULL,
            title TEXT,
            model TEXT,
            permission_mode TEXT,
            state TEXT NOT NULL,
            created_at TEXT NOT NULL,
            last_event_at TEXT,
            harness_session_id TEXT,
            parent_session_id TEXT,
            exit_code INTEGER,
            end_reason TEXT
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS events (
            session_id TEXT NOT NULL REFERENCES sessions(id) ON DELETE CASCADE,
            seq INTEGER NOT NULL,
            at TEXT NOT NULL,
            kind TEXT NOT NULL,
            json TEXT NOT NULL,
            PRIMARY KEY (session_id, seq)
        )
        """,
    ];

    /// <summary>Создаёт недостающие таблицы и ставит <c>user_version</c>; вызывает <paramref name="execute"/> для каждого оператора.</summary>
    public static void Migrate(int foundVersion, Action<string> execute)
    {
        if (foundVersion > CurrentVersion)
        {
            throw new InvalidOperationException(
                $"База создана сборкой новее этой (схема {foundVersion}, умеем до {CurrentVersion}) — обновите rharness.");
        }

        if (foundVersion == CurrentVersion)
        {
            return;
        }

        foreach (var statement in CreateStatements)
        {
            execute(statement);
        }

        execute($"PRAGMA user_version = {CurrentVersion}");
    }
}
