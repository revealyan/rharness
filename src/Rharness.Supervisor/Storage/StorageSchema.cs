namespace Rharness.Supervisor.Storage;

/// <summary>
/// Схема базы (docs/protocol.md, раздел 10) и её миграции. Номер схемы лежит в <c>PRAGMA user_version</c>;
/// шаги (<see cref="Step"/>) применяются по возрастанию версий — только те, что новее найденного номера.
/// Все операторы — <c>CREATE TABLE IF NOT EXISTS</c>: повтор на уже готовой базе безвреден, поэтому пустая база
/// проходит все шаги подряд, чужая — только недостающие. База новее нашей (<c>user_version</c> больше
/// <see cref="CurrentVersion"/>) не открывается: откат программы по Velopack сохранит файл, но работать с ним не будет.
/// Версии заняты по договорённости параллельных веток: 1 — R0.5a (sessions, events), 2 — R0.3a (сайдбар),
/// 12 — R0.6a (этот файл, задачи стикера), 13 — R0.3b (импорт), 14 — MCP, 15 — lifecycle; при слиянии веток
/// номера выстраиваются подряд (данные совместимы — таблицы те же).
/// </summary>
public static class StorageSchema
{
    public const int CurrentVersion = 12;

    public const string SessionsTable = "sessions";

    public const string EventsTable = "events";

    public const string TasksTable = "session_tasks";

    /// <summary>Один шаг миграции: с какой версии схемы появляются эти операторы.</summary>
    public sealed record Step(int Version, string[] Statements);

    public static readonly Step[] Steps =
    [
        new(1,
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
    ];

    /// <summary>Шаги новее <paramref name="foundVersion"/> — по возрастанию версий (порядок в <see cref="Steps"/> не важен).</summary>
    public static IEnumerable<Step> Pending(int foundVersion) => Steps.Where(s => s.Version > foundVersion).OrderBy(s => s.Version);

    /// <summary>Применяет недостающие шаги и ставит <c>user_version</c>; вызывает <paramref name="execute"/> для каждого оператора.</summary>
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
