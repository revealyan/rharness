using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// <c>supervisor/status | restart | logs/tail</c> (R0.8c): статус — child, pid, версия из <see cref="SupervisorInfo.Version"/>,
/// аптайм от заданного «сейчас», пути и живые сессии из менеджера; restart — честно «не поддержан» с причиной;
/// хвост лога — последние N строк кольцевого буфера (200 по умолчанию, 1–2000), вне диапазона — -32602.
/// </summary>
public class SupervisorLifecycleTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static readonly DateTime StartedAt = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Статус_Child_PidВерсия_Аптайм_Пути_ЖивыеСессии_ЧерезРеестр()
    {
        var setup = new ResourcesTestSetup();
        var router = await setup.InitializedRouterAsync();

        var response = await router.CallAsync(2, Methods.SupervisorStatus);
        Assert.Null(response!.Error);
        var status = response.Result(ProtocolJson.Wire.SupervisorStatusResult);
        Assert.Equal((SupervisorMode.Child, SupervisorInfo.Version, 0, (string?)null), (status.Mode, status.Version, status.SessionsLive, status.LogPath));
        Assert.InRange(status.Pid, 1, int.MaxValue);
        Assert.True(status.UptimeMs is >= 0 and < 60_000);
        Assert.Equal(DateTimeKind.Utc, status.StartedAt.Kind);
        Assert.Equal("child", JsonDocument.Parse(response.Result!.Value.GetRawText()).RootElement.GetProperty("mode").GetString()); // enum — строкой
    }

    [Fact]
    public void Статус_АптаймОтЗаданногоВремени_ПутиИСессииИзКонструктора()
    {
        var log = new RingTextWriter(TextWriter.Null, 5);
        var lifecycle = new SupervisorLifecycle(SupervisorMode.Child, 4242, StartedAt, @"C:\data", @"C:\data\rharness.db", () => 3, log, new ShutdownSignal());

        var status = lifecycle.StatusAt(StartedAt.AddMilliseconds(90_000));
        Assert.Equal((4242, 90_000L, @"C:\data", @"C:\data\rharness.db", 3), (status.Pid, status.UptimeMs, status.DataDir, status.DbPath, status.SessionsLive));

        Assert.Equal(0L, lifecycle.StatusAt(StartedAt.AddMinutes(-5)).UptimeMs); // часы ушли назад — не отрицаем
        Assert.Equal(0, SupervisorLifecycle.LiveSessions(new ResourcesTestSetup().Sessions.Manager));
    }

    [Fact]
    public async Task Restart_ВChildРежимеНеПоддержан_СПричиной()
    {
        var router = await new ResourcesTestSetup().InitializedRouterAsync();
        var response = await router.CallAsync(2, Methods.SupervisorRestart);
        Assert.Null(response!.Error);
        var restart = response.Result(ProtocolJson.Wire.SupervisorRestartResult);
        Assert.False(restart.RestartSupported);
        Assert.Contains("child", restart.Reason);
    }

    [Fact]
    public async Task ХвостЛога_ПоследниеСтроки_ПоУмолчанию200_Ограничен2000()
    {
        var inner = new StringWriter();
        var log = new RingTextWriter(inner, 2000);
        for (var i = 1; i <= 2500; i++)
        {
            log.WriteLine($"строка {i}");
        }

        log.Write("без перевода"); // копится до ближайшего WriteLine — в хвост не попадает
        Assert.Equal("строка 2500", Assert.Single(log.Tail(1)));
        Assert.Equal(["строка 2498", "строка 2499", "строка 2500"], log.Tail(3));
        Assert.Equal(2000, log.Count);
        Assert.Equal("строка 501", log.Tail(2000)[0]); // кольцо: первые 500 ушли из памяти…
        Assert.Contains("строка 1" + Environment.NewLine, inner.ToString()); // …а в stderr они были — кольцо только в памяти

        var setup = new ResourcesTestSetup();
        var shutdown = new ShutdownSignal();
        var lifecycle = new SupervisorLifecycle(SupervisorMode.Child, 1, StartedAt, "d", "db", () => 0, log, shutdown);
        var router = SupervisorMethods.CreateRouter(setup.Sessions.Manager, setup.Accounts, setup.HarnessMethods, setup.Detector.Detector, null,
            services: new SupervisorServices(lifecycle));
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var all = (await router.CallAsync(2, Methods.SupervisorLogsTail))!.Result(ProtocolJson.Wire.SupervisorLogsTailResult);
        Assert.Equal(200, all.Lines.Length); // как tail -n 200
        Assert.Equal("строка 2500", all.Lines[^1]);

        var twenty = (await router.CallAsync(3, Methods.SupervisorLogsTail, """{"lines":20}"""))!.Result(ProtocolJson.Wire.SupervisorLogsTailResult);
        Assert.Equal(20, twenty.Lines.Length);

        var none = (await router.CallAsync(4, Methods.SupervisorLogsTail, """{"lines":2000}"""))!.Result(ProtocolJson.Wire.SupervisorLogsTailResult);
        Assert.Equal(2000, none.Lines.Length);

        foreach (var lines in new[] { 0, -1, 2001 })
        {
            var error = await router.CallAsync(5, Methods.SupervisorLogsTail, $$"""{"lines":{{lines}}}""");
            Assert.Equal((int)RpcErrorCode.InvalidParams, error!.Error!.Code);
            Assert.Contains("\"field\":\"lines\"", error.Error.Data!.Value.GetRawText());
        }

        // без лога (дефолтный lifecycle реестра без composition root) — пустой хвост, не ошибка
        var bare = await (await new ResourcesTestSetup().InitializedRouterAsync()).CallAsync(2, Methods.SupervisorLogsTail);
        Assert.Empty(bare!.Result(ProtocolJson.Wire.SupervisorLogsTailResult).Lines);
    }

    [Fact]
    public async Task Shutdown_ОтрицательныйGraceMs_InvalidParams()
    {
        var router = await new ResourcesTestSetup().InitializedRouterAsync();
        var response = await router.CallAsync(2, Methods.SupervisorShutdown, """{"graceMs":-1}""");
        Assert.Equal((int)RpcErrorCode.InvalidParams, response!.Error!.Code);
        Assert.Contains("\"graceMs\"", response.Error.Data!.Value.GetRawText());
    }
}
