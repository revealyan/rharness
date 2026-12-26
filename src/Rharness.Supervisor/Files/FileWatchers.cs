using System.Collections.Concurrent;
using Rharness.Protocol;

namespace Rharness.Supervisor.Files;

/// <summary>
/// Слежение за изменениями в проектах (<c>files/watch</c> → уведомления <c>files/changed</c>, <c>files/unwatch</c> — отписка):
/// по одному <see cref="FileSystemWatcher"/> на проект, рекурсивно. События склеиваются окном <see cref="MergeWindow"/> 300 мс:
/// первое событие открывает окно, всё, что пришло до его конца, уходит одним уведомлением — при непрерывной сборке
/// уведомления идут каждые 300 мс, а не откладываются до тишины. В простое ни таймеров, ни потоке — CPU 0 (АДР-004).
/// Шум (исключённые каталоги, служебные файлы <c>.git</c>) отсеивается здесь; больше <see cref="MaxPaths"/> путей или переполнение
/// буфера наблюдателя — уведомление с пустым <c>paths</c> («перечитай всё»).
/// </summary>
public sealed class FileWatchers(Func<FilesChangedNotification, CancellationToken, Task> notify, TimeSpan? mergeWindow = null, Action<Exception>? onError = null)
    : IAsyncDisposable
{
    public static readonly TimeSpan DefaultMergeWindow = TimeSpan.FromMilliseconds(300);

    public const int MaxPaths = 500;

    private readonly ConcurrentDictionary<string, ProjectWatch> _watches = new(StringComparer.OrdinalIgnoreCase);

    public TimeSpan MergeWindow { get; } = mergeWindow ?? DefaultMergeWindow;

    public int Count => _watches.Count;

    /// <summary>Начать слежение; повторно — ничего (один наблюдатель на проект).</summary>
    public void Watch(string root) => _watches.AddOrUpdate(root, r => new ProjectWatch(this, r), (_, existing) => existing);

    /// <summary>Закончить слежение; false — не следили.</summary>
    public bool Unwatch(string root)
    {
        if (_watches.TryRemove(root, out var watch))
        {
            watch.Dispose();
            return true;
        }

        return false;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var root in _watches.Keys)
        {
            Unwatch(root);
        }

        await Task.CompletedTask;
    }

    /// <summary>Что не стоит показывать: исключённые каталоги (<see cref="FileTree.SkippedDirectories"/>) целиком; из <c>.git</c> — всё, кроме того, по чему виджет git понимает, что статус устарел.</summary>
    public static bool IsNoise(string relative)
    {
        var segments = relative.Split('/');
        if (segments[0].Equals(".git", StringComparison.OrdinalIgnoreCase))
        {
            return segments.Length < 2 || segments[1] is not ("index" or "HEAD" or "packed-refs" or "refs");
        }

        return FileTree.SkippedDirectories.Contains(segments[0], StringComparer.OrdinalIgnoreCase);
    }

    private async Task FlushAsync(ProjectWatch watch)
    {
        if (watch.Take() is not { } paths)
        {
            return;
        }

        try
        {
            await notify(new FilesChangedNotification(watch.Root, paths), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            onError?.Invoke(e); // канал оборвался — слежение не роняем
        }
    }

    private sealed class ProjectWatch : IDisposable
    {
        private readonly FileWatchers _owner;
        private readonly FileSystemWatcher _watcher;
        private readonly object _gate = new();
        private readonly HashSet<string> _pending = new(StringComparer.OrdinalIgnoreCase);
        private Timer? _window;
        private bool _overflow;

        public ProjectWatch(FileWatchers owner, string root)
        {
            _owner = owner;
            Root = root;
            _watcher = new FileSystemWatcher(root)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                InternalBufferSize = 64 * 1024,
            };
            _watcher.Created += (_, e) => Changed(e.FullPath);
            _watcher.Changed += (_, e) => Changed(e.FullPath);
            _watcher.Deleted += (_, e) => Changed(e.FullPath);
            _watcher.Renamed += (_, e) =>
            {
                Changed(e.OldFullPath);
                Changed(e.FullPath);
            };
            _watcher.Error += (_, _) =>
            {
                lock (_gate)
                {
                    _overflow = true; // буфер переполнен — что именно поменялось, неизвестно
                    Arm();
                }
            };
            _watcher.EnableRaisingEvents = true;
        }

        public string Root { get; }

        private void Changed(string fullPath)
        {
            if (IsNoise(PathGuard.Relative(Root, fullPath)))
            {
                return;
            }

            lock (_gate)
            {
                _pending.Add(PathGuard.Relative(Root, fullPath));
                Arm();
            }
        }

        private void Arm() => _window ??= new Timer(_ => _ = _owner.FlushAsync(this), null, _owner.MergeWindow, Timeout.InfiniteTimeSpan);

        /// <summary>Пакет накопленных путей и закрытие окна; null — окна не было. Шум сверх лимита или переполнение — пустой массив.</summary>
        internal string[]? Take()
        {
            lock (_gate)
            {
                if (_window is null)
                {
                    return null;
                }

                _window.Dispose();
                _window = null;
                var paths = _pending.ToArray();
                _pending.Clear();
                var overflow = _overflow;
                _overflow = false;
                return overflow || paths.Length > MaxPaths ? [] : paths;
            }
        }

        public void Dispose()
        {
            _watcher.Dispose();
            lock (_gate)
            {
                _window?.Dispose();
                _window = null;
            }
        }
    }
}
