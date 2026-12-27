namespace Rharness.Supervisor.Storage;

/// <summary>
/// Схема базы (docs/protocol.md, раздел 10) и её миграции. Шаги (<see cref="Steps"/>) применяются по возрастанию
/// версий — только те, что новее найденного номера (<see cref="Pending"/>); номер лежит в <c>PRAGMA user_version</c>.
/// Все операторы — <c>CREATE TABLE IF NOT EXISTS</c> (кроме <c>ALTER</c>-шагов, которые идут один раз благодаря
/// номеру версии): повтор на готовой базе безвреден, поэтому пустая база проходит все шаги подряд, чужая — только
/// недостающие. База новее нашей (<c>user_version</c> больше <see cref="CurrentVersion"/>) не открывается: откат
/// программы по Velopack сохранит файл, но работать с ним не будет.
/// Номера версий закреплены за релизами (2026-12-26): 1 — таблицы R0.5 (АДР-006), 2 — R0.3a (<c>projects</c>,
/// <c>archived_at</c>, <c>project_id</c>), 3–11 — свободны, 12 — R0.6a (<c>session_tasks</c>),
/// 13 — R0.3b (<c>source</c>: live · imported), 14 — R0.8b (<c>mcp_servers</c>), 15 — R0.5c (<c>title_manual</c>: имя от
/// человека, фоновый микрозапрос его не перезаписывает; номер был зарезервирован за lifecycle, но той миграции не понадобилось).
/// </summary>
public static class StorageSchema
{
    public const int CurrentVersion = 15;

    public const string SessionsTable = "sessions";

    public const string EventsTable = "events";

    public const string TasksTable = "session_tasks";

    public const string SourceColumn = "source";

    /// <summary>R0.5c: 1 — имя ручное (<c>session/rename</c>), 0/null — из промпта или от модели.</summary>
    public const string TitleManualColumn = "title_manual";

    public const string McpServersTable = "mcp_servers";

    public const string ProjectsTable = "projects";

    /// <summary>Таблица проектов сайдбара (R0.3): папка уникальна без учёта регистра (Windows); убранный из списка проект — archived_at.</summary>
    public const string ProjectsStatement = """
        CREATE TABLE IF NOT EXISTS projects (
            id TEXT PRIMARY KEY,
            name TEXT NOT NULL,
            path TEXT NOT NULL UNIQUE COLLATE NOCASE,
            created_at TEXT NOT NULL,
            archived_at TEXT
        )
        """;

    /// <summary>Схема версии 1 (R0.5, АДР-006) — как написана в АДР; свежая база получает её, затем шаги добавляют остальное.</summary>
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
        ProjectsStatement,
    ];

    /// <summary>Один шаг миграции: с какой версии схемы появляются эти операторы.</summary>
    public sealed record Step(int Version, string[] Statements);

    /// <summary>Шаги по возрастанию версий; версии без шага (2–11, зарезервированы за другими релизами) пропускаются.</summary>
    public static readonly Step[] Steps =
    [
        new(1, CreateStatements),
        // R0.3a: проекты сайдбара и привязка/архив сессий (ALTER идёт один раз — благодаря номеру версии)
        new(2,
        [
            ProjectsStatement,
            "ALTER TABLE sessions ADD COLUMN archived_at TEXT",
            "ALTER TABLE sessions ADD COLUMN project_id TEXT REFERENCES projects(id) ON DELETE SET NULL",
        ]),
        // задачи стикера (features 3.4): весь список сессии перезаписывается при каждом изменении, порядок — position
        new(12,
        [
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
        ]),
        // R0.3b: откуда строка — live (null = запущена у нас) или imported (foreign/import)
        new(13,
        [
            $"ALTER TABLE {SessionsTable} ADD COLUMN {SourceColumn} TEXT",
        ]),
        // R0.8b: свой реестр MCP-серверов — spec (JSON без секретов; значения env/headers — в хранилище секретов), enabled 0/1
        new(14,
        [
            $"""
            CREATE TABLE IF NOT EXISTS {McpServersTable} (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL UNIQUE,
                spec TEXT NOT NULL,
                enabled INTEGER NOT NULL,
                created_at TEXT NOT NULL
            )
            """,
        ]),
        // R0.5c: имя от человека — фоновый микрозапрос имени (ai-title) его не перезаписывает
        new(15,
        [
            $"ALTER TABLE {SessionsTable} ADD COLUMN {TitleManualColumn} INTEGER",
        ]),
    ];

    /// <summary>Шаги новее <paramref name="foundVersion"/> — по возрастанию версий.</summary>
    public static IEnumerable<Step> Pending(int foundVersion) => Steps.Where(s => s.Version > foundVersion).OrderBy(s => s.Version);

    /// <summary>
    /// Применяет недостающие шаги и ставит <c>user_version</c>; <paramref name="execute"/> выполняет оператор
    /// и возвращает скаляр (для <c>PRAGMA</c>). База новее нашей — ошибка.
    /// </summary>
    public static void Migrate(int foundVersion, Func<string, object?> execute)
    {
        if (foundVersion > CurrentVersion)
        {
            throw new InvalidOperationException(
                $"База создана сборкой новее этой (схема {foundVersion}, умеем до {CurrentVersion}) — обновите rharness.");
        }

        foreach (var step in Pending(foundVersion))
        {
            foreach (var statement in step.Statements)
            {
                execute(statement);
            }
        }

        execute($"PRAGMA user_version = {CurrentVersion}");
    }
}
