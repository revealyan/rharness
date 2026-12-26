using Rharness.Protocol;

namespace Rharness.Supervisor.Files;

/// <summary>
/// Обработчики <c>files/*</c> (docs/protocol.md, раздел 11): корень и путь проверяет <see cref="PathGuard"/>, дальше —
/// блоки (<see cref="FileTree"/>, <see cref="FileText"/>, <see cref="FileImage"/>, <see cref="FileWatchers"/>). Регистрация —
/// <c>SupervisorMethods.Files.cs</c>.
/// </summary>
public sealed class FilesMethods(FileTree tree, FileWatchers watchers) : IAsyncDisposable
{
    public Task<FilesTreeResult> TreeAsync(FilesTreeParams parms, CancellationToken ct)
    {
        var root = PathGuard.RequireExistingRoot(parms.ProjectPath);
        return tree.ListAsync(root, parms.Depth, ct);
    }

    public Task<FilesReadResult> ReadAsync(FilesReadParams parms, CancellationToken ct)
    {
        var (root, full) = RequireFile(parms.ProjectPath, parms.Path);
        return FileText.ReadAsync(full, PathGuard.Relative(root, full), parms.MaxBytes, ct);
    }

    public Task<FilesImageResult> ImageAsync(FilesImageParams parms, CancellationToken ct)
    {
        var (root, full) = RequireFile(parms.ProjectPath, parms.Path);
        return FileImage.ReadAsync(full, PathGuard.Relative(root, full), ct);
    }

    /// <summary>Начинает слежение; изменения придут уведомлениями <c>files/changed</c>. Повторно — ничего.</summary>
    public Task<EmptyResult> WatchAsync(FilesWatchParams parms, CancellationToken ct)
    {
        watchers.Watch(PathGuard.RequireExistingRoot(parms.ProjectPath));
        return Task.FromResult(new EmptyResult());
    }

    /// <summary>Заканчивает слежение; не следили — тоже <c>{}</c> (идемпотентно).</summary>
    public Task<EmptyResult> UnwatchAsync(FilesUnwatchParams parms, CancellationToken ct)
    {
        watchers.Unwatch(PathGuard.RequireRoot(parms.ProjectPath));
        return Task.FromResult(new EmptyResult());
    }

    public ValueTask DisposeAsync() => watchers.DisposeAsync();

    /// <summary>Файл внутри существующего корня: каталог → isDirectory, нет на диске → -32022.</summary>
    private static (string Root, string Full) RequireFile(string? projectPath, string? path)
    {
        var root = PathGuard.RequireExistingRoot(projectPath);
        var full = PathGuard.Resolve(root, FileErrors.Require(path, "path"));
        if (Directory.Exists(full))
        {
            throw FileErrors.IsDirectory(path!);
        }

        if (!File.Exists(full))
        {
            throw FileErrors.NotFound(path!);
        }

        return (root, full);
    }
}
