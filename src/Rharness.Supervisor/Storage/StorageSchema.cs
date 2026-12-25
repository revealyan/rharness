namespace Rharness.Supervisor.Storage;

/// <summary>
/// Схема базы (docs/protocol.md, раздел 10) и её версии. Миграции — шагами: шаг N поднимает базу с версии N-1 на N
/// (<see cref="Steps"/>), номер лежит в <c>PRAGMA user_version</c>; своя версия → ничего, больше своей → база от более
/// новой сборки, читать её нельзя (откат программы по Velopack сохранит файл, но работать с ним не будет).
/// Шаг 1 — таблицы (схема R0.5, без изменений); шаг 2 — R0.3b: колонка <c>source</c> (live · imported).
/// </summary>
public static class StorageSchema
{
    public const int CurrentVersion = 2;

    public const string SessionsTable = "sessions";

    public const string EventsTable = "events";

    public const string SourceColumn = "source";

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
    ];

    /// <summary>Шаг миграции N-1 → N (индекс в массиве = N-1). Каждый шаг идемпотентен в рамках своей версии.</summary>
    private static readonly Action<Func<string, object?>>[] Steps = [CreateTables, AddSourceColumn];

    /// <summary>Применяет недостающие шаги и ставит <c>user_version</c>; <paramref name="execute"/> выполняет оператор и возвращает скаляр.</summary>
    public static void Migrate(int foundVersion, Func<string, object?> execute)
    {
        if (foundVersion > CurrentVersion)
        {
            throw new InvalidOperationException(
                $"База создана сборкой новее этой (схема {foundVersion}, умеем до {CurrentVersion}) — обновите rharness.");
        }

        for (var version = foundVersion; version < CurrentVersion; version++)
        {
            Steps[version](execute);
        }

        execute($"PRAGMA user_version = {CurrentVersion}");
    }

    private static void CreateTables(Func<string, object?> execute)
    {
        foreach (var statement in CreateStatements)
        {
            execute(statement);
        }
    }

    /// <summary>R0.3b: откуда строка — <c>live</c> (null = запущена у нас) или <c>imported</c> (<c>foreign/import</c>).</summary>
    private static void AddSourceColumn(Func<string, object?> execute) =>
        execute($"ALTER TABLE {SessionsTable} ADD COLUMN {SourceColumn} TEXT");
}
