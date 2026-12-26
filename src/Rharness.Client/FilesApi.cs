using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Методы <c>files/*</c> (docs/protocol.md, раздел 11): дерево проекта, чтение текста и картинок, слежение. Все пути —
/// с <c>/</c>, относительно <c>projectPath</c>. Ошибки — <see cref="RpcException"/>: PROJECT_NOT_FOUND, FILE_NOT_FOUND,
/// FILE_TOO_LARGE (картинка больше 10 МБ), INVALID_PARAMS с <c>reason</c> (missing / outsideProject / isDirectory).
/// </summary>
public sealed class FilesApi(RpcConnection connection)
{
    /// <summary>Плоский список записей, отсортированный по пути; <paramref name="depth"/> — сколько уровней (null — всё дерево).
    /// Больше 20 000 записей — <see cref="FilesTreeResult.Truncated"/>.</summary>
    public Task<FilesTreeResult> TreeAsync(string projectPath, int? depth = null, CancellationToken ct = default) =>
        connection.CallAsync<FilesTreeResult>(Methods.FilesTree, new FilesTreeParams(projectPath, depth).ToJson(), ct);

    /// <summary>Текст файла в UTF-8 (<c>encoding</c> — подсказка, как он лежит на диске); бинарный — без содержимого, только mime и размер.
    /// Больше <paramref name="maxBytes"/> (по умолчанию 1 МБ, потолок 8 МБ) — <see cref="FilesReadResult.Truncated"/>.</summary>
    public Task<FilesReadResult> ReadAsync(string projectPath, string path, int? maxBytes = null, CancellationToken ct = default) =>
        connection.CallAsync<FilesReadResult>(Methods.FilesRead, new FilesReadParams(projectPath, path, maxBytes).ToJson(), ct);

    /// <summary>Картинка целиком в base64 (до 10 МБ) с размерами из заголовка; <paramref name="maxWidth"/> принят, но пока не действует.</summary>
    public Task<FilesImageResult> ImageAsync(string projectPath, string path, int? maxWidth = null, CancellationToken ct = default) =>
        connection.CallAsync<FilesImageResult>(Methods.FilesImage, new FilesImageParams(projectPath, path, maxWidth).ToJson(), ct);

    /// <summary>Следить за проектом: изменения придут <see cref="Changed"/> (окно слияния 300 мс). Повторно — ничего.</summary>
    public Task WatchAsync(string projectPath, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.FilesWatch, new FilesWatchParams(projectPath).ToJson(), ct);

    /// <summary>Закончить слежение; не следили — тоже <c>{}</c> (идемпотентно).</summary>
    public Task UnwatchAsync(string projectPath, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.FilesUnwatch, new FilesUnwatchParams(projectPath).ToJson(), ct);

    /// <summary>
    /// Уведомление <c>files/changed</c>: что поменялось с прошлого уведомления в следимых проектах. Пути относительны корня;
    /// пустой <c>paths</c> — изменений слишком много, дешевле перечитать дерево. Поднимается в потоке цикла чтения канала.
    /// </summary>
    public event Action<FilesChangedNotification>? Changed
    {
        add => connection.FilesChanged += value;
        remove => connection.FilesChanged -= value;
    }
}
