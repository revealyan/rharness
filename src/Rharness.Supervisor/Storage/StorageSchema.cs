namespace Rharness.Supervisor.Storage;

/// <summary>
/// Схема базы (docs/protocol.md, раздел 10) и её версии. Миграции — <c>CREATE TABLE IF NOT EXISTS</c>: номер схемы
/// лежит в <c>PRAGMA user_version</c>; 0 → создаём текущую, своя → ничего, больше своей → база от более новой
/// сборки, читать её нельзя (откат программы по Velopack сохранит файл, но работать с ним не будет).
/// Версии заняты по договорённости параллельных веток: 2 — R0.3a (сайдбар), 12 — R0.6a (этот файл, задачи), 13 — R0.3b.
/// </summary>
public static class StorageSchema
{
    public const int CurrentVersion = 12;

    public const string SessionsTable = "sessions";

    public const string EventsTable = "events";

    public const string TasksTable = "session_tasks";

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
        // задачи стикера (features 3.4): весь список сессии перезаписывается при каждом изменении, порядок — position
        """
        CREATE TABLE IF NOT EXISTS session_tasks (
            session_id TEXT NOT NULL REFERENCES sessions(id) ON DELETE CASCADE,
            position INTEGER NOT NULL,
            id TEXT NOT NULL,
            content TEXT NOT NULL,
            active_form TEXT,
            status TEXT NOT NULL,
            updated_at TEXT NOT NULL,
            source TEXT NOT NULL,
            PRIMARY KEY (session_id, position)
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
