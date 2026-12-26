namespace Rharness.Supervisor.Storage;

/// <summary>
/// Схема базы (docs/protocol.md, раздел 10) и её версии. Миграции — шагами: шаг N поднимает базу с версии N-1 на N
/// (<see cref="Steps"/>, индекс = N-1), номер лежит в <c>PRAGMA user_version</c>; своя версия → ничего, больше своей →
/// база от более новой сборки, читать её нельзя (откат программы по Velopack сохранит файл, но работать с ним не будет).
/// Номера версий закреплены за релизами (2026-12-26, головная сессия): 1 — таблицы R0.5 (АДР-006), 2 — R0.3a
/// (<c>projects</c>, <c>archived_at</c>), 3–11 — свободны, 12 — R0.6a, 13 — R0.3b (<c>source</c>: live · imported),
/// 14 — R0.8b (<c>mcp_servers</c>: свой реестр MCP-серверов).
/// </summary>
public static class StorageSchema
{
    public const int CurrentVersion = 14;

    public const string SessionsTable = "sessions";

    public const string EventsTable = "events";

    public const string SourceColumn = "source";

    public const string McpServersTable = "mcp_servers";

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

    /// <summary>Шаги миграции по номеру целевой версии (индекс = версия − 1); зарезервированные за другими релизами — пустые до их слияния.</summary>
    private static readonly Action<Func<string, object?>>[] Steps = CreateSteps();

    private static Action<Func<string, object?>>[] CreateSteps()
    {
        Action<Func<string, object?>>[] steps = new Action<Func<string, object?>>[CurrentVersion];
        steps[0] = CreateTables;
        for (var version = 2; version <= 12; version++)
        {
            steps[version - 1] = Reserved(version); // 2 — R0.3a, 12 — R0.6a: заполняются при их слиянии; остальные свободны
        }

        steps[12] = AddSourceColumn; // 13 — R0.3b
        steps[13] = CreateMcpServersTable; // 14 — R0.8b
        return steps;
    }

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

    /// <summary>
    /// R0.8b: свой реестр MCP-серверов. <c>spec</c> — JSON спецификации без секретов (транспорт, команда, аргументы, url);
    /// значения env и headers — в хранилище секретов под <c>id</c> строки. <c>enabled</c> — 0/1.
    /// </summary>
    private static void CreateMcpServersTable(Func<string, object?> execute) =>
        execute(
            $"""
            CREATE TABLE IF NOT EXISTS {McpServersTable} (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL UNIQUE,
                spec TEXT NOT NULL,
                enabled INTEGER NOT NULL,
                created_at TEXT NOT NULL
            )
            """);

    private static Action<Func<string, object?>> Reserved(int version) => _ =>
    {
    };
}
