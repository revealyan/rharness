namespace Rharness.Protocol;

/// <summary>
/// <c>params</c> запроса <c>foreign/list</c> (R0.3b, features 2.5): чужие сессии харнеса в его родном хранилище
/// (у Claude Code — <c>~/.claude/projects/&lt;slug&gt;/&lt;id&gt;.jsonl</c>), только чтение. Наша база — источник правды
/// (развилка 4), поэтому чужая сессия появляется у нас только после <c>foreign/import</c>.
/// </summary>
/// <param name="Harness">Имя из <c>harnesses/catalog</c>; чужие сессии другого харнеса → NOT_SUPPORTED.</param>
/// <param name="IncludeImported">Показывать и те, что уже импортированы (<c>imported: true</c>); по умолчанию скрыты.</param>
public sealed record ForeignListParams(string Harness, bool IncludeImported = false);

/// <summary>
/// Строка чужой сессии — сводка по файлу родного хранилища. Для списка читаются только голова и хвост файла (у владельца
/// файлы до 160 МБ — полный разбор только при импорте), поэтому <see cref="MessageCount"/> при <see cref="Sampled"/> —
/// нижняя граница (посчитана в прочитанном окне).
/// </summary>
/// <param name="NativeId">Id сессии самого харнеса (имя файла без <c>.jsonl</c>; у Claude — UUID) — ключ для <c>foreign/import</c> и <c>--resume</c>.</param>
/// <param name="ProjectPath">Папка проекта сессии: <c>cwd</c> записи; нет записи — восстановлено из slug (приблизительно: <c>-</c> в имени каталога неотличим от разделителя).</param>
/// <param name="Title">Имя: <c>custom-title</c> › <c>ai-title</c> › <c>summary</c> › первая реплика человека (до 60 симв.).</param>
/// <param name="StartedAt">Первая запись с timestamps; нет — время создания файла.</param>
/// <param name="LastAt">Последняя запись с timestamp; нет — время изменения файла.</param>
/// <param name="MessageCount">Записи <c>user</c> + <c>assistant</c> в прочитанном окне (см. <see cref="Sampled"/>).</param>
/// <param name="Version">Версия харнеса из записей (<c>version</c>).</param>
/// <param name="GitBranch">Ветка из записей (<c>gitBranch</c>).</param>
/// <param name="IsSidechain">Весь файл — ветка сабагента (<c>isSidechain: true</c>); в списке по умолчанию таких нет — вложенные файлы не перечисляются.</param>
/// <param name="ParentNativeId">Родитель сабагента (каталог <c>&lt;id&gt;/subagents/</c>); null — обычная сессия.</param>
/// <param name="Imported">Уже в нашей базе (<c>source: imported</c>).</param>
/// <param name="Model">Модель из последнего ответа ассистента.</param>
/// <param name="SizeBytes">Размер файла — дешёвая мера «большая сессия» без чтения.</param>
/// <param name="Sampled">Файл больше окна чтения: <see cref="MessageCount"/> — нижняя граница, время конца — по хвосту.</param>
public sealed record ForeignSessionInfo(
    string NativeId,
    string ProjectPath,
    string? Title,
    DateTime StartedAt,
    DateTime LastAt,
    int MessageCount,
    string? Version,
    string? GitBranch,
    bool IsSidechain,
    string? ParentNativeId,
    bool Imported = false,
    string? Model = null,
    long SizeBytes = 0,
    bool Sampled = false);

/// <summary><c>result</c> запроса <c>foreign/list</c>: последние сверху. <paramref name="ImportedCount"/> — сколько строк с <c>source: imported</c> у этого харнеса в нашей базе (не зависит от фильтра).</summary>
public sealed record ForeignListResult(ForeignSessionInfo[] Sessions, int ImportedCount);

/// <summary><c>params</c> запроса <c>foreign/import</c>: одна чужая сессия → строка и события в нашей базе. Повторный импорт того же <paramref name="NativeId"/> заменяет прежний.</summary>
public sealed record ForeignImportParams(string Harness, string NativeId);

/// <summary>
/// <c>result</c> запроса <c>foreign/import</c>. <paramref name="SessionId"/> — наш id: с ним работают <c>session/history</c>,
/// <c>session/rename</c>, <c>resumeSessionId</c> и <c>foreign/forget</c>.
/// </summary>
/// <param name="EventCount">Событий записано (в порядке <c>seq</c> с 1).</param>
/// <param name="SkippedLines">Строк файла пропущено: не JSON или без известного <c>type</c>.</param>
/// <param name="Truncated">Файл больше 50 МБ или 20 000 строк — импортированы только последние 2 000 записей.</param>
public sealed record ForeignImportResult(string SessionId, int EventCount, int SkippedLines, bool Truncated);

/// <summary><c>params</c> запроса <c>foreign/forget</c>: удалить импортированную строку и её события из нашей базы (родной файл не трогается).</summary>
public sealed record ForeignForgetParams(string SessionId);
