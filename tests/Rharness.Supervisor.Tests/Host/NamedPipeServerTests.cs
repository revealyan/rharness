using System.IO;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// <see cref="NamedPipeServer"/> (R0.5b) на временном имени пайпа, с реестром методов на фейках: подключение пары и рукопожатие,
/// запрос-ответ, уведомление в поток текущего клиента, уведомления во время висящего чтения не блокируют канал, отключение
/// клиента не роняет процесс (следующий подключается), второй клиент ждёт первого, клиент без <c>.out</c> — сброс пары,
/// имя занято другим сервером — «уже работает», shutdown по пайпу — код 0 и EOF у клиента, несовпадение версии закрывает
/// только клиента, простой: без клиентов код 0, живая сессия держит, подключённый клиент — не простой.
/// </summary>
public class NamedPipeServerTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static string NewName() => "rharness-tests-" + Guid.NewGuid().ToString("N");

    private sealed record Running(NamedPipeServer Pipe, Task<int> Run, ShutdownSignal Shutdown, OutboundCalls Outbound, SwitchableTextWriter Output, StringWriter Log);

    /// <summary>Пайпы занимает сразу (как Program — до базы): второй сервер с тем же именем падает здесь, а не в RunAsync.</summary>
    private static Running Start(string pipeName, Func<int>? liveSessions = null, TimeSpan? idleTimeout = null, TimeSpan? pairTimeout = null)
    {
        var log = new StringWriter();
        var output = new SwitchableTextWriter(log);
        var writer = new RpcWriter(output);
        var outbound = new OutboundCalls(writer);
        var shutdown = new ShutdownSignal();
        var setup = new ResourcesTestSetup();
        var live = liveSessions ?? (() => 0);
        var lifecycle = new SupervisorLifecycle(SupervisorMode.Standalone, 1, DateTime.UtcNow, "d", "db", live, null, shutdown);
        var server = new NamedPipeServer(NamedPipeServer.Listen(pipeName),
            () => SupervisorMethods.CreateRouter(setup.Sessions.Manager, setup.Accounts, setup.HarnessMethods, setup.Detector.Detector, null,
                services: new SupervisorServices(lifecycle)),
            writer, outbound, output, shutdown, live, idleTimeout ?? TimeSpan.FromMinutes(5), log, pairTimeout);
        return new Running(server, server.RunAsync(TestContext.Current.CancellationToken), shutdown, outbound, output, log);
    }

    private static async Task StopAsync(Running server)
    {
        server.Shutdown.Request(RpcHost.ExitCodeEof);
        Assert.Equal(RpcHost.ExitCodeEof, await server.Run.WaitAsync(Timeout, TestContext.Current.CancellationToken));
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < Timeout, "условие не наступило");
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Подключение_HandshakeЗапросОтветУведомление_ОтключениеНеРвётПроцесс_СледующийКлиент()
    {
        var name = NewName();
        var server = Start(name);
        using (var client = new PipeTestClient(name))
        {
            var hello = await client.InitializeAsync();
            Assert.Equal(ProtocolInfo.Version, hello.Result(ProtocolJson.Wire.InitializeResult).ProtocolVersion);
            var status = await client.CallAsync(2, Methods.SupervisorStatus);
            Assert.Equal(SupervisorMode.Standalone, status.Result(ProtocolJson.Wire.SupervisorStatusResult).Mode);
            var list = await client.CallAsync(3, Methods.SessionList);
            Assert.Empty(list.Result(ProtocolJson.Wire.SessionListResult).Sessions);
            Assert.True(server.Pipe.ClientConnected);
            Assert.NotNull(server.Output.Target); // писатель канала направлен в поток клиента

            await server.Outbound.NotifyTasksChangedAsync(new("s_1"), TestContext.Current.CancellationToken);
            var notification = await client.ReceiveAsync();
            Assert.Equal(Methods.SessionTasksChanged, notification.Method);
        }

        await UntilAsync(() => !server.Pipe.ClientConnected);
        Assert.False(server.Run.IsCompleted); // клиент ушёл — процесс жив
        Assert.Null(server.Output.Target); // писать некому
        await server.Outbound.NotifyTasksChangedAsync(new("s_1"), TestContext.Current.CancellationToken); // без клиента — молча, без исключения

        using var next = new PipeTestClient(name);
        Assert.Equal(5, (await next.CallAsync(5, Methods.SessionList)).Id);
        await StopAsync(server);
        var log = server.Log.ToString();
        Assert.Contains("клиент подключён", log);
        Assert.Contains("клиент отключился", log);
    }

    [Fact]
    public async Task ВторойКлиентПокаПервыйПодключён_Ждёт_ПослеОтключенияПодключается()
    {
        var name = NewName();
        var server = Start(name);
        using var first = new PipeTestClient(name);
        await first.InitializeAsync();
        Assert.Throws<TimeoutException>(() => new PipeTestClient(name, timeoutMs: 400)); // один клиент за раз
        Assert.False(server.Run.IsCompletedSuccessfully);

        first.Dispose();
        await UntilAsync(() => !server.Pipe.ClientConnected);
        using var second = new PipeTestClient(name, timeoutMs: 5000);
        Assert.Equal(2, (await second.CallAsync(2, Methods.SessionList)).Id);
        await StopAsync(server);
    }

    [Fact]
    public async Task ИмяЗанятоДругимСервером_УжеРаботает_НеОшибка()
    {
        var name = NewName();
        var server = Start(name);
        var error = Assert.ThrowsAny<Exception>(() => Start(name)); // второй экземпляр падает на Listen — до базы
        Assert.True(NamedPipeServer.IsAlreadyRunning(error), error.GetType().Name + ": " + error.Message);
        Assert.False(server.Run.IsCompleted); // первый продолжает слушать
        using var client = new PipeTestClient(name);
        Assert.Equal(ProtocolInfo.Version, (await client.InitializeAsync()).Result(ProtocolJson.Wire.InitializeResult).ProtocolVersion);
        await StopAsync(server);
    }

    [Fact]
    public async Task УведомленияВоВремяВисящегоЧтения_ДоходятСерией_КаналНеБлокируется()
    {
        // живьём запись в серверный пайп не завершалась, пока клиент не прочтёт (буфер по умолчанию 0 — см. PipeBufferBytes):
        // RpcHost ждёт строку на .in, а серия уведомлений в .out без единого чтения клиента должна и завершиться, и дойти целиком
        var name = NewName();
        var server = Start(name);
        using var client = new PipeTestClient(name);
        await client.InitializeAsync();
        for (var i = 1; i <= 20; i++)
        {
            await server.Outbound.NotifyTasksChangedAsync(new("s_" + i), TestContext.Current.CancellationToken).WaitAsync(Timeout, TestContext.Current.CancellationToken);
        }

        for (var i = 1; i <= 20; i++)
        {
            var notification = await client.ReceiveAsync();
            Assert.Equal(Methods.SessionTasksChanged, notification.Method);
            Assert.Equal("s_" + i, notification.Params(ProtocolJson.Wire.SessionTasksChangedNotification).SessionId);
        }

        await StopAsync(server);
    }

    [Fact]
    public async Task КлиентБезOut_СбросПары_СледующийКлиентПодключается()
    {
        var name = NewName();
        var server = Start(name, pairTimeout: TimeSpan.FromMilliseconds(200));
        var half = new PipeTestClient(name, openOutbound: false); // только .in — как клиент, оборвавшийся между открытиями
        await UntilAsync(() => server.Log.ToString().Contains("сброс"));
        Assert.False(server.Run.IsCompleted);
        half.Dispose();

        using var full = new PipeTestClient(name);
        Assert.Equal(ProtocolInfo.Version, (await full.InitializeAsync()).Result(ProtocolJson.Wire.InitializeResult).ProtocolVersion);
        Assert.True(server.Pipe.ClientConnected);
        await StopAsync(server);
    }

    [Fact]
    public async Task ShutdownПоПайпу_ОтветУшёл_СерверВышелСКодом0_КлиентВидитEOF()
    {
        var name = NewName();
        var server = Start(name);
        using var client = new PipeTestClient(name);
        await client.InitializeAsync();
        var bye = await client.CallAsync(2, Methods.SupervisorShutdown, """{"graceMs":1000}""");
        Assert.Equal(RpcHost.ExitCodeEof, bye.Result(ProtocolJson.Wire.SupervisorShutdownResult).ExitCode);
        Assert.Null(await client.ReadLineAsync()); // EOF: соединение закрыто после выхода
        Assert.Equal(RpcHost.ExitCodeEof, await server.Run.WaitAsync(Timeout, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task НесовпадениеВерсии_ЗакрываетсяТолькоКлиент_СерверЖив()
    {
        var name = NewName();
        var server = Start(name);
        using var bad = new PipeTestClient(name);
        var error = await bad.CallAsync(1, Methods.Initialize, """{"protocolVersion":"2"}""");
        Assert.Equal((int)RpcErrorCode.ProtocolVersionMismatch, error.Error!.Code);
        Assert.Null(await bad.ReadLineAsync()); // EOF: это соединение закрыли
        Assert.False(server.Run.IsCompleted);

        using var good = new PipeTestClient(name);
        Assert.Equal(ProtocolInfo.Version, (await good.InitializeAsync(1)).Result(ProtocolJson.Wire.InitializeResult).ProtocolVersion); // рукопожатие своё у каждого
        await StopAsync(server);
        Assert.Contains("другой версией протокола", server.Log.ToString());
    }

    [Fact]
    public async Task ПростойБезКлиентов_Код0_ЖиваяСессияДержит()
    {
        var live = 1;
        var server = Start(NewName(), () => live, TimeSpan.FromMilliseconds(300));
        await Task.Delay(900, TestContext.Current.CancellationToken);
        Assert.False(server.Run.IsCompleted); // сессия жива — не выходим

        live = 0;
        Assert.Equal(RpcHost.ExitCodeEof, await server.Run.WaitAsync(Timeout, TestContext.Current.CancellationToken));
        Assert.Contains("простой", server.Log.ToString());
    }

    [Fact]
    public async Task Простой_ПодключённыйКлиентНеПростой_ОтсчётСОтключения()
    {
        var name = NewName();
        var server = Start(name, idleTimeout: TimeSpan.FromMilliseconds(300));
        using (var client = new PipeTestClient(name))
        {
            await client.InitializeAsync();
            await Task.Delay(700, TestContext.Current.CancellationToken); // дольше таймаута простоя — но клиент подключён
            Assert.False(server.Run.IsCompleted);
        }

        Assert.Equal(RpcHost.ExitCodeEof, await server.Run.WaitAsync(Timeout, TestContext.Current.CancellationToken));
        Assert.Contains("клиент отключился", server.Log.ToString());
    }
}
