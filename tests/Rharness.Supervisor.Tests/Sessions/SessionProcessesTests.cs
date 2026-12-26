using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>
/// Процессы и порты на настоящей таблице ОС (features 3.8): фейковый харнес отдаёт pid тест-хоста — дерево строится от него,
/// слушающие порты теста (<c>TcpListener</c>/<c>UdpClient</c> в том же процессе) находятся по владельцу; подписка шлёт снимки
/// с интервалом не меньше секунды и замолкает после <c>unwatch</c> и закрытия сессии.
/// </summary>
public class SessionProcessesTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static int HostPid => Environment.ProcessId;

    /// <summary>Процесс с таким pid ещё есть в ОС.</summary>
    private static bool IsAlive(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    [Fact]
    public async Task ProcessList_ДеревоОтPidХарнеса_ИмяРодительСтартПамять()
    {
        var setup = new SessionsTestSetup(adapterFactory: () => new FakeHarnessAdapter { Pid = HostPid });
        await using var manager = setup.Manager;
        var (adapter, result) = await setup.StartAsync(prompt: "процессы", ct: Ct);

        var list = await manager.ProcessesAsync(new SessionFilterParams(result.SessionId), Ct);
        var root = Assert.Single(list.Processes, p => p.Pid == HostPid);
        Assert.Equal((result.SessionId, root.Name), (root.SessionId, Process.GetCurrentProcess().ProcessName + ".exe"));
        Assert.NotNull(root.ParentPid);
        Assert.NotNull(root.StartTime);
        Assert.True(root.WorkingSetMb > 0);
        Assert.Null(root.CpuMs); // первый замер
        Assert.All(list.Processes, p => Assert.Equal(result.SessionId, p.SessionId));
        Assert.All(list.Processes.Where(p => p.Pid != HostPid), p => Assert.Contains(list.Processes, parent => parent.Pid == p.ParentPid)); // внуки — только через родителя в списке

        // без фильтра — та же живая сессия; незнакомая — SESSION_NOT_FOUND; умершая (ещё в списке) — PROCESS_DIED; закрытая — SESSION_NOT_FOUND.
        // Параллельные тесты спавнят и убивают детей тест-хоста (например, rharness-supervisor.exe в SupervisorProcessTests) — между двумя
        // замерами дерево меняется, поэтому сравниваем только тех, кто пережил оба замера (R0.8c: с третьим процессным тестом — мигало)
        var all = await manager.ProcessesAsync(new SessionFilterParams(), Ct);
        Assert.All(list.Processes.Where(p => IsAlive(p.Pid)), p => Assert.Contains(all.Processes, a => a.Pid == p.Pid));
        var unknown = await SessionAssert.ErrorOf(manager.ProcessesAsync(new SessionFilterParams("s_nope"), Ct));
        Assert.Equal((int)RpcErrorCode.SessionNotFound, unknown.Code);
        adapter.Die();
        await setup.WaitForEventsAsync(2, Ct);
        // состояние «умер» применяет насос асинхронно относительно появления события в канале — ждём, а не assert сразу
        await setup.WaitUntilAsync(() => IsProcessDied(manager, result.SessionId), Ct);
        var died = await SessionAssert.ErrorOf(manager.ProcessesAsync(new SessionFilterParams(result.SessionId), Ct));
        Assert.Equal((int)RpcErrorCode.ProcessDied, died.Code);
        await manager.CloseAsync(new(result.SessionId), Ct);
        await setup.WaitUntilAsync(() => IsSessionNotFound(manager, result.SessionId), Ct);
        var closed = await SessionAssert.ErrorOf(manager.ProcessesAsync(new SessionFilterParams(result.SessionId), Ct));
        Assert.Equal((int)RpcErrorCode.SessionNotFound, closed.Code);
    }

    [Fact]
    public async Task PortsList_ПортТестХостаНайденПоВладельцу()
    {
        var setup = new SessionsTestSetup(adapterFactory: () => new FakeHarnessAdapter { Pid = HostPid });
        await using var manager = setup.Manager;
        var (_, result) = await setup.StartAsync(ct: Ct);

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var listener6 = new TcpListener(IPAddress.IPv6Loopback, 0);
        listener6.Start();
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        try
        {
            var tcpPort = ((IPEndPoint)listener.LocalEndpoint).Port;
            var tcp6Port = ((IPEndPoint)listener6.LocalEndpoint).Port;
            var udpPort = ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
            var ports = await manager.PortsAsync(new SessionFilterParams(result.SessionId), Ct);

            var dump = string.Join("; ", ports.Ports.Select(p => $"{p.Protocol} {p.Address}:{p.Port} pid={p.Pid}")) + $" | ищем tcp {tcpPort}, tcp6 {tcp6Port}, udp {udpPort}, pid {HostPid}";
            Assert.True(ports.Ports.Any(p => p.Protocol == PortProtocol.Tcp && p.Address == "127.0.0.1" && p.Port == tcpPort && p.Pid == HostPid), dump);
            Assert.True(ports.Ports.Any(p => p.Protocol == PortProtocol.Tcp && p.Address == "::1" && p.Port == tcp6Port && p.Pid == HostPid), dump);
            Assert.True(ports.Ports.Any(p => p.Protocol == PortProtocol.Udp && p.Port == udpPort && p.Pid == HostPid), dump);
            Assert.All(ports.Ports, p => Assert.Equal(HostPid, p.Pid)); // чужие порты системы не попадают
            Assert.All(ports.Ports, p => Assert.Equal(result.SessionId, p.SessionId));
        }
        finally
        {
            listener.Stop();
            listener6.Stop();
        }
    }

    [Fact]
    public async Task Watch_СнимкиПоИнтервалу_UnwatchТишина_CloseГасит()
    {
        var setup = new SessionsTestSetup(adapterFactory: () => new FakeHarnessAdapter { Pid = HostPid });
        await using var manager = setup.Manager;
        var (_, result) = await setup.StartAsync(ct: Ct);

        Assert.Equal((2000, 1000, 60000, 5000), (SessionManager.WatchInterval(null), SessionManager.WatchInterval(100), SessionManager.WatchInterval(999_999), SessionManager.WatchInterval(5000)));
        await manager.WatchAsync(new ProcessWatchParams(result.SessionId, 500), Ct); // минимум 1000
        Assert.True(manager.IsWatched(result.SessionId));
        try
        {
            await setup.WaitUntilAsync(() => Snapshots(setup).Count >= 3, Ct);
        }
        catch (OperationCanceledException)
        {
            Assert.Fail($"первый watch: {Snapshots(setup).Count} снимков за 5 с; подписка: {manager.IsWatched(result.SessionId)}, последняя ошибка снимка: {manager.LastWatchFailure}");
        }
        var snapshots = Snapshots(setup);
        Assert.All(snapshots, s => Assert.Equal(result.SessionId, s.SessionId));
        Assert.Contains(snapshots[0].Processes, p => p.Pid == HostPid);
        Assert.True(snapshots[1].At - snapshots[0].At >= TimeSpan.FromMilliseconds(900), "интервал меньше секунды");
        Assert.NotNull(snapshots[1].Processes.First(p => p.Pid == HostPid).CpuMs); // второй замер — прирост известен

        await manager.UnwatchAsync(new(result.SessionId), Ct);
        Assert.False(manager.IsWatched(result.SessionId));
        await Task.Delay(1500, Ct);
        var quiet = Snapshots(setup).Count;
        await Task.Delay(1500, Ct);
        Assert.Equal(quiet, Snapshots(setup).Count); // тишина

        await manager.WatchAsync(new ProcessWatchParams(result.SessionId, 1000), Ct);
        try
        {
            await setup.WaitUntilAsync(() => Snapshots(setup).Count > quiet, Ct);
        }
        catch (OperationCanceledException)
        {
            Assert.Fail($"второй watch без снимков за 5 с; подписка: {manager.IsWatched(result.SessionId)}, последняя ошибка снимка: {manager.LastWatchFailure}");
        }
        await manager.CloseAsync(new(result.SessionId), Ct);
        Assert.False(manager.IsWatched(result.SessionId));
        await manager.UnwatchAsync(new("s_nope"), Ct); // идемпотентно
    }

    private static List<ProcessSnapshotNotification> Snapshots(SessionsTestSetup setup) =>
        setup.Frames().Where(f => f.Method == Methods.ProcessSnapshot)
            .Select(f => f.Params!.Value.Deserialize(ProtocolJson.Wire.ProcessSnapshotNotification)!)
            .ToList();

    private static bool IsProcessDied(SessionManager manager, string sessionId)
    {
        try
        {
            manager.ProcessesAsync(new SessionFilterParams(sessionId), Ct).GetAwaiter().GetResult();
            return false;
        }
        catch (RpcException e)
        {
            return e.Error.Code == (int)RpcErrorCode.ProcessDied;
        }
    }

    private static bool IsSessionNotFound(SessionManager manager, string sessionId)
    {
        try
        {
            manager.ProcessesAsync(new SessionFilterParams(sessionId), Ct).GetAwaiter().GetResult();
            return false;
        }
        catch (RpcException e)
        {
            return e.Error.Code == (int)RpcErrorCode.SessionNotFound;
        }
    }
}
