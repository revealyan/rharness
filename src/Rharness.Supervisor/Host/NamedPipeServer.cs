using System.IO.Pipes;
using System.Text;
using Rharness.Protocol;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Хост standalone (АДР-002, R0.5b): слушает <b>пару</b> именованных пайпов адреса <see cref="Pipes.BaseName"/> — <c>.in</c>
/// (клиент → супервизор) и <c>.out</c> (супервизор → клиент), по одному клиенту за раз (второй ждёт в Connect, пока первый
/// не отключится; параллельные клиенты — R0.10). Два однонаправленных пайпа вместо дуплекса (решение головной сессии): на
/// каждом дескрипторе ровно одна операция — читаем <c>.in</c>, пишем <c>.out</c>. Настоящая причина зависания записи на этой
/// машине была не в дуплексе, а в буфере пайпа по умолчанию (<see cref="PipeBufferBytes"/>). Клиент открывает <c>.in</c>, затем
/// <c>.out</c>; супервизор принимает пару — оба конца за <see cref="PairTimeout"/>, иначе сброс (трубы выбрасываются, слушаем
/// заново). На каждого клиента — свой <see cref="RpcHost"/>
/// поверх своего роутера (<c>routerFactory</c>: рукопожатие у каждого своё) и общий писатель (<see cref="RpcWriter"/> через
/// <see cref="SwitchableTextWriter"/> — цель переключается на <c>.out</c> клиента). Отключение клиента — не событие для процесса:
/// сессии живут, ждём следующего. Выход — по <see cref="ShutdownSignal"/> (<c>supervisor/shutdown</c>) или по таймауту простоя:
/// нет клиента и нет живых сессий дольше <c>idleTimeout</c> → код 0. Имя занято другим процессом — <see cref="Listen"/> бросает,
/// Program понимает это как «уже работает» (код 0).
/// </summary>
public sealed partial class NamedPipeServer(
    NamedPipeServer.Pipes pipes,
    Func<MethodRouter> routerFactory,
    RpcWriter writer,
    OutboundCalls outbound,
    SwitchableTextWriter output,
    ShutdownSignal shutdown,
    Func<int> liveSessions,
    TimeSpan idleTimeout,
    TextWriter? log = null,
    TimeSpan? pairTimeout = null)
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Сколько ждать <c>.out</c> после подключения <c>.in</c>: клиент открывает их один за другим.</summary>
    public static readonly TimeSpan DefaultPairTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Клиент подключён прямо сейчас (не больше одного).</summary>
    public bool ClientConnected { get; private set; }

    /// <summary>С какого момента нет ни клиента, ни живых сессий; простой отсчитывается отсюда.</summary>
    public DateTime IdleSince { get; private set; } = DateTime.UtcNow;

    /// <summary>Пайпы адреса заняты другим процессом — «уже работает», не ошибка.</summary>
    public static bool IsAlreadyRunning(Exception error) => error is UnauthorizedAccessException or IOException;

    /// <summary>Сколько ждать второй конец пары.</summary>
    public TimeSpan PairTimeout { get; } = pairTimeout ?? DefaultPairTimeout;

    private enum Step
    {
        /// <summary>Пара собрана — обслуживать клиента.</summary>
        Serve,

        /// <summary>Сброс: новый клиент не пришёл или не открыл <c>.out</c> — слушаем заново.</summary>
        Next,

        /// <summary>Выход (shutdown, отмена, имя занято).</summary>
        Exit,
    }

    /// <summary>Слушает до сигнала выхода (явного или по простоя); возвращает код из сигнала — 0.</summary>
    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var watch = WatchIdleAsync(stop.Token);
        Log($"standalone: слушаю пайпы {pipes.BaseName}{SupervisorPipeName.InboundSuffix} (клиент → я) и .out (я → клиент); простой до выхода {idleTimeout.TotalMinutes:0.##} мин");
        var current = pipes; // занята заранее — до базы (Program): второй экземпляр выходит, не тронув базу
        while (!shutdown.IsRequested && !stop.IsCancellationRequested)
        {
            var step = await AcceptAsync(current, stop.Token).ConfigureAwait(false);
            if (step == Step.Exit)
            {
                break;
            }

            if (step == Step.Serve)
            {
                try
                {
                    await ServeAsync(current, stop.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested)
                {
                    break;
                }
            }

            current.Dispose();
            if (shutdown.IsRequested || stop.IsCancellationRequested || !Relisten(ref current))
            {
                break;
            }
        }

        current.Dispose();
        stop.Cancel();
        await watch.ConfigureAwait(false);
        return shutdown.IsRequested ? await shutdown.Completion.ConfigureAwait(false) : RpcHost.ExitCodeEof;
    }

    /// <summary>Клиент на <c>.in</c>, затем его <c>.out</c> за <see cref="PairTimeout"/>.</summary>
    private async Task<Step> AcceptAsync(Pipes pair, CancellationToken ct)
    {
        var inbound = pair.Inbound.WaitForConnectionAsync(ct);
        Observe(inbound);
        if (await Task.WhenAny(inbound, shutdown.Completion).ConfigureAwait(false) != inbound)
        {
            return Step.Exit; // вышли (shutdown или простой), пока ждали клиента
        }

        try
        {
            await inbound.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Step.Exit;
        }
        catch (IOException e)
        {
            Log($"подключение к .in не принято: {e.Message}");
            return Step.Next;
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(PairTimeout);
        var outbound = pair.Outbound.WaitForConnectionAsync(deadline.Token);
        Observe(outbound);
        if (await Task.WhenAny(outbound, shutdown.Completion).ConfigureAwait(false) != outbound)
        {
            return Step.Exit;
        }

        try
        {
            await outbound.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Step.Exit;
        }
        catch (OperationCanceledException)
        {
            Log($"клиент не открыл {SupervisorPipeName.OutboundSuffix} за {PairTimeout.TotalSeconds:0.#} с — сброс");
            return Step.Next;
        }
        catch (IOException e)
        {
            Log($"подключение к .out не принято: {e.Message}");
            return Step.Next;
        }

        return Step.Serve;
    }

    /// <summary>Один клиент: новый роутер (своё рукопожатие), тот же писатель — в его <c>.out</c>; до EOF, -32001 или сигнала выхода.</summary>
    private async Task ServeAsync(Pipes pair, CancellationToken ct)
    {
        using var reader = new StreamReader(pair.Inbound, Utf8, detectEncodingFromByteOrderMarks: true, bufferSize: 4096, leaveOpen: true);
        var stream = new StreamWriter(pair.Outbound, Utf8, bufferSize: 4096, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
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

    /// <summary>Слушаем заново для следующего клиента; false — имя тем временем занял другой процесс («уже работает», выходим с кодом 0).</summary>
    private bool Relisten(ref Pipes current)
    {
        try
        {
            current = Listen(current.BaseName);
            return true;
        }
        catch (Exception e) when (IsAlreadyRunning(e))
        {
            Log($"пайпы {current.BaseName} заняты — уже работает другой процесс; выходим с кодом 0");
            return false;
        }
    }

    /// <summary>Отмененный accept падает с OperationCanceledException — гасим, чтобы не было необработанного исключения задачи.</summary>
    private static void Observe(Task accepting) =>
        _ = accepting.ContinueWith(static t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

    private void Log(string message) => log?.WriteLine($"rharness-supervisor: {message}");
}
