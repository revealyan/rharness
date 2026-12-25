using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;

namespace Rharness.Client;

/// <summary>
/// Транспорт «супервизор — потомок» (режим child, АДР-002): stdin/stdout процесса — канал (UTF-8 без BOM, одна строка —
/// один кадр), stderr — только лог, держим хвост последних 4 КБ (<see cref="TransportClosed.StderrTail"/>).
/// Процесс запускается в конструкторе — ошибка запуска бросается сразу. <see cref="DisposeAsync"/>: закрыть stdin
/// (EOF → супервизор сам убивает сессии и выходит с кодом 0), подождать <see cref="GracePeriod"/>, иначе kill-tree
/// (<see cref="StdioChildTransport.Exit"/>). Пишет кадры по одному через семафор — без перемешивания.
/// </summary>
public sealed partial class StdioChildTransport : IDuplexTransport
{
    /// <summary>Сколько ждём корректного выхода по EOF, прежде чем убивать дерево процессов.</summary>
    public static readonly TimeSpan GracePeriod = TimeSpan.FromSeconds(5);

    private readonly Process _process;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly TaskCompletionSource<TransportClosed> _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _disposed;

    /// <param name="exePath">Полный путь к rharness-supervisor — его нашёл <see cref="ISupervisorLocator"/>.</param>
    /// <exception cref="Win32Exception">Не удалось запустить процесс.</exception>
    public StdioChildTransport(string exePath)
    {
        _process = Process.Start(new ProcessStartInfo(exePath)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true,
        }) ?? throw new InvalidOperationException($"Не удалось запустить {exePath}.");
        _stderrPump = PumpStderrAsync(); // stderr читаем сразу: полная труба заблокировала бы супервизора на записи в лог
        _ = WatchExitAsync();
    }

    /// <summary>PID потомка — для логов и карточки «Процесс».</summary>
    public int Id => _process.Id;

    /// <inheritdoc />
    public Task<TransportClosed> Closed => _closed.Task;

    /// <inheritdoc />
    public async Task WriteAsync(string frame, CancellationToken ct = default)
    {
        await _writeGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await _process.StandardInput.WriteAsync(frame).ConfigureAwait(false);
            await _process.StandardInput.FlushAsync().ConfigureAwait(false);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<string> ReadAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        while (true)
        {
            var line = await _process.StandardOutput.ReadLineAsync(ct).ConfigureAwait(false);
            if (line is null)
            {
                yield break;
            }

            yield return line;
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            await _process.StandardInput.DisposeAsync().ConfigureAwait(false);
        }
        catch (IOException)
        {
            // процесс умер раньше, чем закрыли stdin — канал уже оборван, WatchExit сам закроет транспорт
        }

        try
        {
            await _closed.Task.WaitAsync(GracePeriod, CancellationToken.None).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            KillTree();
            await _closed.Task.ConfigureAwait(false);
        }

        _writeGate.Dispose();
        _process.Dispose();
    }
}
