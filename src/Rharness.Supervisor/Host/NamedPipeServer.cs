using System.IO.Pipes;
using System.Text;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Хост standalone (АДР-002, R0.5b): слушает именованный пайп <c>pipeName</c>, по одному клиенту за раз (второй ждёт
/// в Connect, пока первый не отключится; параллельные клиенты — R0.10, развилка 10). На каждого клиента — свой
/// <see cref="RpcHost"/> поверх своего роутера (<c>routerFactory</c>: рукопожатие у каждого своё) и общего писателя
/// (<see cref="RpcWriter"/> через <see cref="SwitchableTextWriter"/> — цель переключается на поток клиента). Отключение
/// клиента — не событие для процесса: сессии живут, ждём следующего. Выход — по <see cref="ShutdownSignal"/>
/// (<c>supervisor/shutdown</c>) или по таймауту простоя: нет клиента и нет живых сессий дольше <c>idleTimeout</c> → код 0.
/// Пайп доступен только текущему пользователю (<see cref="PipeOptions.CurrentUserOnly"/>). Пайп с таким именем уже
/// слушает другой процесс — конструктор трубы бросает исключение, Program понимает его как «уже работает» (код 0).
/// </summary>
public sealed class NamedPipeServer(
    string pipeName,
    Func<MethodRouter> routerFactory,
    RpcWriter writer,
    OutboundCalls outbound,
    SwitchableTextWriter output,
    ShutdownSignal shutdown,
    Func<int> liveSessions,
    TimeSpan idleTimeout,
    TextWriter? log = null)
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Клиент подключён прямо сейчас (не больше одного).</summary>
    public bool ClientConnected { get; private set; }

    /// <summary>С какого момента нет ни клиента, ни живых сессий; простой отсчитывается отсюда.</summary>
    public DateTime IdleSince { get; private set; } = DateTime.UtcNow;

    /// <summary>Пайп занят другим процессом-владельцем того же имени — «уже работает», не ошибка.</summary>
    public static bool IsAlreadyRunning(Exception error) => error is UnauthorizedAccessException or IOException;

    /// <summary>Слушает до сигнала выхода (явного или по простоя); возвращает код из сигнала — 0.</summary>
    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var pipe = CreatePipe();
        var watch = WatchIdleAsync(stop.Token);
        Log($"standalone: слушаю пайп {pipeName} (простой до выхода {idleTimeout.TotalMinutes:0.##} мин)");

        while (!shutdown.IsRequested && !stop.IsCancellationRequested)
        {
            var accepting = pipe.WaitForConnectionAsync(stop.Token);
            _ = accepting.ContinueWith(static t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            if (await Task.WhenAny(accepting, shutdown.Completion).ConfigureAwait(false) != accepting)
            {
                break; // вышли (shutdown или простой), пока ждали клиента; зависший accept умрёт вместе с процессом
            }

            try
            {
                await accepting.ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                break;
            }
            catch (IOException e)
            {
                Log($"подключение не принято: {e.Message}");
                continue;
            }

            try
            {
                await ServeAsync(pipe, stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                break;
            }
            finally
            {
                Disconnect(pipe);
            }
        }

        stop.Cancel();
        await watch.ConfigureAwait(false);
        return shutdown.IsRequested ? await shutdown.Completion.ConfigureAwait(false) : RpcHost.ExitCodeEof;
    }

    private NamedPipeServerStream CreatePipe() =>
        new(pipeName, PipeDirection.InOut, maxNumberOfServerInstances: 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    /// <summary>Один клиент: новый роутер (своё рукопожатие), тот же писатель — в его поток; до EOF, -32001 или сигнала выхода.</summary>
    private async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        using var reader = new StreamReader(pipe, Utf8, detectEncodingFromByteOrderMarks: true, bufferSize: 4096, leaveOpen: true);
        var stream = new StreamWriter(pipe, Utf8, bufferSize: 4096, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
        output.Target = stream;
        ClientConnected = true;
        Log("клиент подключён");
        int code;
        try
        {
            var host = new RpcHost(reader, writer, routerFactory(), outbound, log, shutdown);
            code = await host.RunAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            ClientConnected = false;
            output.Target = null;
            IdleSince = DateTime.UtcNow;
            try
            {
                await stream.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException)
            {
                // труба уже оборвана — читатель это и заметил
            }
        }

        Log(code == RpcHost.ExitCodeProtocolMismatch
            ? "клиент с другой версией протокола — соединение закрыто, супервизор продолжает работу"
            : "клиент отключился");
    }

    /// <summary>Простой: раз в период (четверть таймаута, 250 мс…5 с) — клиент есть или сессии живы → отсчёт заново; иначе код 0.</summary>
    private async Task WatchIdleAsync(CancellationToken ct)
    {
        var period = TimeSpan.FromMilliseconds(Math.Clamp(idleTimeout.TotalMilliseconds / 4, 250, 5000));
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(period, ct).ConfigureAwait(false);
                if (ClientConnected || liveSessions() > 0)
                {
                    IdleSince = DateTime.UtcNow;
                }
                else if (DateTime.UtcNow - IdleSince >= idleTimeout)
                {
                    Log($"standalone: простой {idleTimeout.TotalSeconds:0.#} с без клиентов и живых сессий — выходим с кодом 0");
                    shutdown.Request(RpcHost.ExitCodeEof);
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // вышли по другой причине — цикл больше не нужен
        }
    }

    private static void Disconnect(NamedPipeServerStream pipe)
    {
        try
        {
            if (pipe.IsConnected)
            {
                pipe.Disconnect();
            }
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
            // клиент уже ушёл — следующий WaitForConnectionAsync всё равно начнёт заново
        }
    }

    private void Log(string message) => log?.WriteLine($"rharness-supervisor: {message}");
}
