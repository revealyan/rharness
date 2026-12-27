using System.Threading.Channels;
using Rharness.Protocol;
using Rharness.Supervisor.Files;

namespace Rharness.Supervisor.Tests.Files;

/// <summary>files/watch → files/changed: относительные пути, окно слияния 300 мс, шум (bin/obj/node_modules, служебное .git) отсеян, отписка, сверх 500 путей — пустой paths.</summary>
public class FileWatchersTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private readonly TempProject _project = new();
    private readonly Channel<FilesChangedNotification> _notifications = Channel.CreateUnbounded<FilesChangedNotification>();
    private readonly List<Exception> _errors = [];

    public void Dispose() => _project.Dispose();

    private FileWatchers Create(TimeSpan? window = null) =>
        new((n, _) =>
        {
            _notifications.Writer.TryWrite(n);
            return Task.CompletedTask;
        }, window, _errors.Add);

    private async Task<FilesChangedNotification> NextAsync(TimeSpan? timeout = null) =>
        await _notifications.Reader.ReadAsync().AsTask().WaitAsync(timeout ?? Timeout, TestContext.Current.CancellationToken);

    private async Task NothingAsync(TimeSpan window)
    {
        await Task.Delay(window + TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
        Assert.False(_notifications.Reader.TryRead(out _), "уведомление не ждали");
    }

    [Fact]
    public async Task ИзменениеФайла_УведомлениеСОтносительнымПутём_ПовторныйWatchНичего()
    {
        await using var watchers = Create();
        watchers.Watch(_project.Root);
        watchers.Watch(_project.Root);
        Assert.Equal(1, watchers.Count);

        _project.File("src/sub/a.cs", "x");
        var first = await NextAsync();

        Assert.Equal(_project.Root, first.ProjectPath);
        Assert.Contains("src/sub/a.cs", first.Paths);
        Assert.Empty(_errors);
    }

    [Fact]
    public async Task ОкноСклейки_ЗаписиВнутриОкна_ОднимУведомлением()
    {
        // окно с запасом: под нагрузкой задержки растягиваются, а записи должны остаться внутри окна
        await using var watchers = Create(TimeSpan.FromMilliseconds(2500));
        watchers.Watch(_project.Root);

        _project.File("a.txt", "1");
        await Task.Delay(100, TestContext.Current.CancellationToken);
        _project.File("b.txt", "2");
        await Task.Delay(100, TestContext.Current.CancellationToken);
        _project.File("c.txt", "3");
        var batch = await NextAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(["a.txt", "b.txt", "c.txt"], batch.Paths.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ШумОтсеян_GitIndexПроходит()
    {
        await using var watchers = Create(TimeSpan.FromMilliseconds(200));
        watchers.Watch(_project.Root);

        _project.File("bin/x.dll", "x");
        _project.File("obj/y.obj", "x");
        _project.File("node_modules/z/index.js", "x");
        _project.File(".git/objects/ab/cdef", "x");
        _project.File(".git/HEAD.lock", "x");
        await NothingAsync(TimeSpan.FromMilliseconds(200));

        _project.File(".git/index", "x");
        var signal = await NextAsync();

        Assert.Equal([".git/index"], signal.Paths);
        Assert.False(FileWatchers.IsNoise(".git/refs/heads/main"));
        Assert.False(FileWatchers.IsNoise("src/Program.cs"));
        Assert.True(FileWatchers.IsNoise("Bin/Debug/x.dll"));
    }

    [Fact]
    public async Task Отписка_УведомленийБольшеНет()
    {
        await using var watchers = Create();
        watchers.Watch(_project.Root);
        Assert.True(watchers.Unwatch(_project.Root));
        Assert.False(watchers.Unwatch(_project.Root));
        Assert.Equal(0, watchers.Count);

        _project.File("a.txt", "x");
        await NothingAsync(TimeSpan.FromMilliseconds(300));
    }

    [Fact]
    public async Task БольшеЛимитаПутей_ПустойМассив()
    {
        await using var watchers = Create(TimeSpan.FromSeconds(10)); // окно вместит запись всех файлов даже под нагрузкой
        watchers.Watch(_project.Root);
        var gen = _project.Dir("gen");

        for (var i = 0; i < FileWatchers.MaxPaths + 1; i++)
        {
            await File.WriteAllTextAsync(Path.Combine(gen, $"f{i}.txt"), "x", TestContext.Current.CancellationToken);
        }

        var collapsed = await NextAsync(TimeSpan.FromSeconds(20));
        Assert.Empty(collapsed.Paths); // 501 > 500 — «перечитай всё»
    }
}
