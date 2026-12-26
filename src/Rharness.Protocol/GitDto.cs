namespace Rharness.Protocol;

/// <summary>
/// Состояние файла в рабочей копии git (буквы porcelain v1): <see cref="Modified"/> (M) · <see cref="Added"/> (A) ·
/// <see cref="Deleted"/> (D) · <see cref="Renamed"/> (R, со старым путём) · <see cref="Copied"/> (C, со старым путём) ·
/// <see cref="Untracked"/> (?, новый, ещё не в индексе) · <see cref="Ignored"/> (!) · <see cref="Unmerged"/> (UU/AA/DD — конфликт).
/// Файл может встретиться дважды — как staged и как не staged (как в списках Changes / Staged Changes VS Code).
/// </summary>
public enum FileStatus { Modified, Added, Deleted, Renamed, Copied, Untracked, Ignored, Unmerged }

/// <summary>Вид строки в хунке диффа: добавлена, удалена, контекст, маркер «нет перевода строки в конце файла».</summary>
public enum DiffLineKind { Add, Del, Ctx, NoNewline }

/// <summary>Одна строка хунка: текст без маркера <c>+ -</c> и номер в старой/новой версии (null — строке нет номера).</summary>
public sealed record DiffLine(DiffLineKind Kind, string Text, int? OldNumber, int? NewNumber);

/// <summary>Хунок: диапазон старых и новых строк (<c>@@ -a,b +c,d @@</c>) и его строки по порядку.</summary>
public sealed record DiffHunk(int OldStart, int OldCount, int NewStart, int NewCount, DiffLine[] Lines);

/// <summary>
/// Структурированный дифф одного файла — тот же DTO для <c>git/diff</c> и для виджета диффа события <c>fileEdit</c>
/// (строку <c>diff</c> события разбирает <see cref="UnifiedDiff.Parse"/>). <see cref="OldPath"/> null — файл новый,
/// <see cref="NewPath"/> null — удалён; <see cref="Binary"/> = true — хунков нет (гит показывает только «бинарные файлы различаются»).
/// </summary>
public sealed record FileDiff(string? OldPath, string? NewPath, bool Binary, DiffHunk[] Hunks);

/// <summary><c>params</c> запроса <c>git/status</c>.</summary>
public sealed record GitStatusParams(string ProjectPath);

/// <summary>Изменение одного файла: путь с <c>/</c>, состояние, в индексе ли изменение (staged), старый путь для R/C.</summary>
public sealed record FileChange(string Path, FileStatus Status, bool Staged, string? OldPath);

/// <summary><c>result</c> запроса <c>git/status</c>: ветка, её upstream и расхождение с ним (по состоянию на последний fetch).</summary>
/// <param name="Branch">Имя ветки; <c>HEAD</c> — при отделённом HEAD (detached).</param>
public sealed record GitStatusResult(string Branch, string? Upstream, int Ahead, int Behind, FileChange[] Changes);

/// <summary><c>params</c> запроса <c>git/diff</c>: изменения в рабочей копии или в индексе (staged), всех файлов или одного.</summary>
/// <param name="Path">Один файл или каталог (с <c>/</c>, относительно корня проекта); null — все изменения.</param>
/// <param name="Staged">true — индекс против HEAD (<c>--cached</c>), иначе рабочая копия против индекса.</param>
/// <param name="ContextLines">Строк контекста вокруг изменений (по умолчанию 3, 0 — только изменённые строки).</param>
public sealed record GitDiffParams(string ProjectPath, string? Path = null, bool Staged = false, int? ContextLines = null);

/// <summary><c>result</c> запроса <c>git/diff</c> и часть <see cref="GitShowResult"/>: файлы, счётчики ± по всем хункам.</summary>
/// <param name="Truncated">Вывод git обрезан по лимиту (4 МБ) — показаны не все файлы/хунки.</param>
public sealed record GitDiffResult(FileDiff[] Files, int Additions, int Deletions, bool Truncated = false);

/// <summary><c>params</c> запроса <c>git/log</c>: история текущей ветки страницами.</summary>
/// <param name="Limit">Сколько коммитов на страницу (по умолчанию 50, не больше 1000).</param>
/// <param name="Path">История только этого файла/каталога.</param>
/// <param name="Cursor">Хеш последнего коммита прошлой страницы (<c>nextCursor</c>); null — с HEAD.</param>
public sealed record GitLogParams(string ProjectPath, int? Limit = null, string? Path = null, string? Cursor = null);

/// <summary>Статистика коммита по первому родителю (для слияния — относительно первой ветки): строки ± и число файлов.</summary>
public sealed record CommitStats(int Additions, int Deletions, int Files);

/// <summary>Коммит истории.</summary>
/// <param name="Parents">Хеши родителей; у корневого коммита пусто, у слияния — два и больше.</param>
/// <param name="AuthoredAt">Время автора, UTC.</param>
/// <param name="Body">Текст после строки темы; null — только тема.</param>
public sealed record CommitInfo(
    string Hash,
    string ShortHash,
    string[] Parents,
    string Author,
    DateTime AuthoredAt,
    string Subject,
    string? Body,
    CommitStats Stats);

/// <summary><c>result</c> запроса <c>git/log</c>; <see cref="NextCursor"/> — есть ещё страницы, иначе null.</summary>
public sealed record GitLogResult(CommitInfo[] Commits, string? NextCursor);

/// <summary><c>params</c> запроса <c>git/show</c>: коммит и его дифф к родителю.</summary>
/// <param name="Path">Ограничить дифф одним файлом/каталогом.</param>
public sealed record GitShowParams(string ProjectPath, string Hash, string? Path = null);

/// <summary><c>result</c> запроса <c>git/show</c>.</summary>
public sealed record GitShowResult(CommitInfo Commit, GitDiffResult Diff);

/// <summary><c>params</c> запроса <c>git/branches</c>.</summary>
public sealed record GitBranchesParams(string ProjectPath);

/// <summary>Локальная ветка: имя, upstream и расхождение с ним (null — upstream нет), текущая ли, хеш вершины и её коммит.</summary>
public sealed record BranchInfo(
    string Name,
    string? Upstream,
    int? Ahead,
    int? Behind,
    bool Current,
    string Tip,
    DateTime? LastCommitAt,
    string? Subject);

/// <summary><c>result</c> запроса <c>git/branches</c>: локальные ветки по имени; <see cref="Detached"/> — HEAD отделён,
/// тогда <see cref="Current"/> = <c>HEAD</c> и ни одна ветка не <c>current</c>.</summary>
public sealed record GitBranchesResult(string Current, bool Detached, BranchInfo[] Branches);
