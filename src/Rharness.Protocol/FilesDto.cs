namespace Rharness.Protocol;

/// <summary>Вид записи в дереве файлов: каталог или файл.</summary>
public enum FileKind { Dir, File }

/// <summary>
/// Кодировка текстового файла на диске; в канал содержимое всегда уходит строкой UTF-8, а кодировка — подсказка
/// оболочке (сохранять с тем же BOM, показывать «UTF-16»). <see cref="Utf8Bom"/> — UTF-8 с BOM; <see cref="Latin1"/> —
/// байты не сошлись как UTF-8, отданы один к одному (ISO-8859-1).
/// </summary>
public enum FileEncoding { Utf8, Utf8Bom, Utf16, Latin1 }

/// <summary><c>params</c> запроса <c>files/tree</c> (docs/protocol.md, раздел 11).</summary>
/// <param name="ProjectPath">Корень проекта — абсолютный путь к папке; все пути в ответе относительны ему.</param>
/// <param name="Depth">Сколько уровней вложенности вернуть (1 — только прямые записи); null — всё дерево.</param>
public sealed record FilesTreeParams(string ProjectPath, int? Depth = null);

/// <summary>Запись дерева: путь с <c>/</c> относительно корня проекта, размер (только файл, байты), время изменения (UTC).</summary>
/// <param name="Ignored">В git-репозитории — файл или каталог целиком попадает под .gitignore (свернувшиеся каталоги вроде
/// <c>node_modules/</c> идут одной записью с <see cref="FileKind.Dir"/>); вне репозитория всегда false.</param>
public sealed record FileEntry(string Path, FileKind Kind, long? Size, DateTime? ModifiedAt, bool Ignored);

/// <summary><c>result</c> запроса <c>files/tree</c>: плоский список, отсортированный по пути; каталоги, в которых нет
/// показанных файлов, тоже входят (в git-репозитории пустые каталоги не показываются — git их не знает).</summary>
/// <param name="Root">Канонический корень, к которому относительны пути (как его понял супервизор).</param>
/// <param name="Truncated">Записей было больше лимита (20 000) или заданного <c>maxEntries</c> — список обрезан по лимиту.</param>
public sealed record FilesTreeResult(string Root, FileEntry[] Entries, bool Truncated);

/// <summary><c>params</c> запроса <c>files/read</c>.</summary>
/// <param name="MaxBytes">Потолок читаемого текста в байтах; по умолчанию 1 МБ, больше 8 МБ не читаем. Больше — <see cref="FilesReadResult.Truncated"/>.</param>
public sealed record FilesReadParams(string ProjectPath, string Path, int? MaxBytes = null);

/// <summary>
/// <c>result</c> запроса <c>files/read</c>. Текст: <see cref="Binary"/> = false, <see cref="Content"/> в UTF-8,
/// <see cref="Encoding"/>, <see cref="Language"/> по расширению (null — неизвестно). Бинарный файл (NUL в первых 8 КБ):
/// <see cref="Binary"/> = true, содержимого нет, только <see cref="Mime"/> и <see cref="Size"/>.
/// </summary>
/// <param name="Path">Тот же относительный путь, что в запросе (с <c>/</c>).</param>
/// <param name="Size">Полный размер файла в байтах, даже если содержимое обрезано.</param>
/// <param name="Truncated">Содержимое обрезано по <c>maxBytes</c>.</param>
public sealed record FilesReadResult(
    string Path,
    long Size,
    bool Binary,
    string? Content = null,
    FileEncoding? Encoding = null,
    bool Truncated = false,
    string? Language = null,
    string? Mime = null);

/// <summary><c>params</c> запроса <c>files/image</c>.</summary>
/// <param name="MaxWidth">Зарезервировано на будущее (ресайз не делается): файл уходит целиком.</param>
public sealed record FilesImageParams(string ProjectPath, string Path, int? MaxWidth = null);

/// <summary><c>result</c> запроса <c>files/image</c>: файл целиком в base64 (до 10 МБ) и размеры из заголовка
/// (PNG, JPEG, GIF, BMP, WebP; иначе null).</summary>
public sealed record FilesImageResult(string Mime, string Base64, int? Width, int? Height);

/// <summary><c>params</c> запроса <c>files/watch</c>: следить за изменениями в проекте (рекурсивно).</summary>
public sealed record FilesWatchParams(string ProjectPath);

/// <summary><c>params</c> запроса <c>files/unwatch</c>.</summary>
public sealed record FilesUnwatchParams(string ProjectPath);

/// <summary>
/// Уведомление <c>files/changed</c>: что поменялось с прошлого уведомления (окно слияния 300 мс). Пути относительны корню,
/// с <c>/</c>. Пустой <see cref="Paths"/> — изменений слишком много (больше 500), оболочке дешевле перечитать дерево целиком.
/// Изменения внутри исключённых каталогов (<c>bin</c>, <c>obj</c>, <c>node_modules</c>, служебные файлы <c>.git</c>) не приходят,
/// кроме <c>.git/index</c>, <c>.git/HEAD</c> и <c>.git/refs</c> — по ним виджет git понимает, что статус устарел.
/// </summary>
public sealed record FilesChangedNotification(string ProjectPath, string[] Paths);
