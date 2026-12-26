using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Tests.Sessions;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// <c>supervisor/shutdown</c> (R0.8c) в хосте: сессии закрываются как <c>session/close</c> (события конца уходят в канал до
/// ответа), ответ уходит, чтение stdin останавливается, код выхода 0 — по <see cref="ShutdownSignal"/>, а не по EOF;
/// <c>graceMs</c> — потолок ожидания: не закрывшиеся за него процессы добьёт Job Object.
/// </summary>
public class SupervisorShutdownTests
{
    private const string Shutdown = """{"jsonrpc":"2.0","id":2,"method":"supervisor/shutdown","params":{"graceMs":5000}}""";

    private const string AfterShutdown = """{"jsonrpc":"2.0","id":3,"method":"session/list"}""";

    [Fact]
    public async Task Shutdown_ЖиваяСессияЗакрыта_ОтветУшёл_Код0_БезEOF()
    {
        var setup = new ResourcesTestSetup();
        var (_, started) = await setup.Sessions.StartAsync(ct: TestContext.Current.CancellationToken);
        Assert.Equal(1, SupervisorLifecycle.LiveSessions(setup.Sessions.Manager));

        var shutdown = new ShutdownSignal();
        var lifecycle = new SupervisorLifecycle(SupervisorMode.Child, 1, DateTime.UtcNow, "d", "db",
            () => SupervisorLifecycle.LiveSessions(setup.Sessions.Manager), null, shutdown);
        var router = SupervisorMethods.CreateRouter(setup.Sessions.Manager, setup.Accounts, setup.HarnessMethods, setup.Detector.Detector, null,
            services: new SupervisorServices(lifecycle));

        // stdin не кончается: выходит сам, по сигналу — строку после shutdown уже не разбираем
        using var stdin = new HangingReader(HostTest.Initialize, Shutdown);
        var output = new StringWriter();
        var writer = new RpcWriter(output);
        var host = new RpcHost(stdin, writer, router, new OutboundCalls(writer), null, shutdown);

        var code = await host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(RpcHost.ExitCodeEof, code);
        Assert.True(shutdown.IsRequested);

        var responses = RpcFraming.DecodeAll(output.ToString()).ToList();
        Assert.Equal([1L, 2L], responses.Select(r => r.Id).ToArray()); // session/list после shutdown не отвечен
        var result = responses.Find(2).Result(ProtocolJson.Wire.SupervisorShutdownResult);
        Assert.Equal((1, 0), (result.ClosedSessions, result.ExitCode));

        await setup.Sessions.WaitUntilAsync(() => setup.Sessions.Events().Any(e => e.Kind == Kinds.SessionEnd), TestContext.Current.CancellationToken);
        Assert.Empty(setup.Sessions.Manager.List()); // сессии в списке нет — как после session/close
        var kinds = setup.Sessions.Events().Select(e => e.Kind).ToArray();
        Assert.Equal([Kinds.ProcessState, Kinds.SessionEnd], kinds[^2..]); // processState(running) был на старте; конец — exited + sessionEnd(closed)
    }

    [Fact]
    public async Task Shutdown_СессияНеЗакрываетсяЗаГрейс_ВсёРавноКод0()
    {
        var setup = new ResourcesTestSetup();
        var sessions = new SessionsTestSetup(adapterFactory: static () => new FakeHarnessAdapter { HangOnDispose = true });
        await sessions.StartAsync(ct: TestContext.Current.CancellationToken);
        var shutdown = new ShutdownSignal();
        var lifecycle = new SupervisorLifecycle(SupervisorMode.Child, 1, DateTime.UtcNow, "d", "db",
            () => SupervisorLifecycle.LiveSessions(sessions.Manager), null, shutdown);
        var router = SupervisorMethods.CreateRouter(sessions.Manager, setup.Accounts, setup.HarnessMethods, setup.Detector.Detector, null,
            services: new SupervisorServices(lifecycle));

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var (code, responses) = await HostTest.RunAsync(
            HostTest.Initialize + "\n" + """{"jsonrpc":"2.0","id":2,"method":"supervisor/shutdown","params":{"graceMs":100}}""" + "\n", router);
        Assert.Equal(RpcHost.ExitCodeEof, code);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), "не должны были ждать вечно");
        var result = responses.Find(2).Result(ProtocolJson.Wire.SupervisorShutdownResult);
        Assert.Equal((1, 0), (result.ClosedSessions, result.ExitCode));
    }

    [Fact]
    public async Task Shutdown_БезСессий_ЗатемEOF_ОдинКод0()
    {
        var setup = new ResourcesTestSetup();
        var shutdown = new ShutdownSignal();
        var lifecycle = new SupervisorLifecycle(SupervisorMode.Child, 1, DateTime.UtcNow, "d", "db", () => 0, null, shutdown);
        var router = SupervisorMethods.CreateRouter(setup.Sessions.Manager, setup.Accounts, setup.HarnessMethods, setup.Detector.Detector, null,
            services: new SupervisorServices(lifecycle));

        // сигнал и EOF почти одновременно: код один, строка после shutdown не разобрана
        var (code, responses) = await HostTest.RunAsync(HostTest.Initialize + "\n" + Shutdown + "\n" + AfterShutdown + "\n", router, shutdown);

        Assert.Equal(RpcHost.ExitCodeEof, code);
        var result = responses.Find(2).Result(ProtocolJson.Wire.SupervisorShutdownResult);
        Assert.Equal((0, 0), (result.ClosedSessions, result.ExitCode));
        Assert.DoesNotContain(responses, response => response.Id == 3);
    }

    /// <summary>stdin, который не кончается: строки отдаёт по одной, дальше ждёт отмены (как открытая труба оболочки).</summary>
    private sealed class HangingReader(params string[] lines) : TextReader
    {
        private int _next;

        public override async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            if (_next < lines.Length)
            {
                return lines[_next++];
            }

            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // «конец stdin» — тест отпускает читателя после выхода хоста
            }

            return null;
        }

        public override Task<string?> ReadLineAsync() => ReadLineAsync(CancellationToken.None).AsTask();
    }
}
