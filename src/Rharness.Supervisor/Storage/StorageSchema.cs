namespace Rharness.Supervisor.Storage;

/// <summary>
/// Схема базы (docs/protocol.md, раздел 10) и её версии. Номер схемы лежит в <c>PRAGMA user_version</c>:
/// 0 → создаём текущую (<see cref="CreateStatements"/>); своя → ничего; меньше своей — шаги <see cref="Upgrades"/>
/// по одному на версию (R0.3: 1 → 2 — таблица <c>projects</c> и колонки <c>archived_at</c>, <c>project_id</c> у сессий);
/// больше своей → база от более новой сборки, читать её нельзя (откат программы по Velopack сохранит файл, но работать
/// с ним не будет). Каждый шаг — <c>CREATE TABLE IF NOT EXISTS</c> / <c>ALTER TABLE ADD COLUMN</c> — повтор безопасен.
/// </summary>
public static class StorageSchema
{
    public const int CurrentVersion = 2;

    public const string SessionsTable = "sessions";

    public const string EventsTable = "events";

    public const string ProjectsTable = "projects";

    /// <summary>Таблица проектов сайдбара (R0.3): папка уникальна без учёта регистра (Windows); убранный проект — <c>archived_at</c>.</summary>
    public const string ProjectsStatement = """
        CREATE TABLE IF NOT EXISTS projects (
            id TEXT PRIMARY KEY,
            name TEXT NOT NULL,
            path TEXT NOT NULL UNIQUE COLLATE NOCASE,
            created_at TEXT NOT NULL,
            archived_at TEXT
        )
        """;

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
            end_reason TEXT,
            archived_at TEXT,
            project_id TEXT REFERENCES projects(id) ON DELETE SET NULL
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
        ProjectsStatement,
    ];

    /// <summary>Шаги обновления: ключ — версия, которую нашли; значения — выполнить по порядку и стать на версию выше.</summary>
    public static readonly IReadOnlyDictionary<int, string[]> Upgrades = new Dictionary<int, string[]>
    {
        [1] =
        [
            ProjectsStatement,
            "ALTER TABLE sessions ADD COLUMN archived_at TEXT",
            "ALTER TABLE sessions ADD COLUMN project_id TEXT REFERENCES projects(id) ON DELETE SET NULL",
        ],
    };

    /// <summary>Приводит схему к <see cref="CurrentVersion"/>; вызывает <paramref name="execute"/> для каждого оператора.</summary>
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

        if (foundVersion == 0)
        {
            foreach (var statement in CreateStatements)
            {
                execute(statement);
            }
        }
        else
        {
            for (var version = foundVersion; version < CurrentVersion; version++)
            {
                if (!Upgrades.TryGetValue(version, out var steps))
                {
                    throw new InvalidOperationException($"Нет шага обновления схемы с версии {version} до {version + 1}.");
                }

                foreach (var statement in steps)
                {
                    execute(statement);
                }
            }
        }

        execute($"PRAGMA user_version = {CurrentVersion}");
    }
}
