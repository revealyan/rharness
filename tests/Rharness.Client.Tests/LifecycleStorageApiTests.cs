using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>
/// R0.8c: <c>SupervisorApi</c> и <c>StorageApi</c> поверх фасада — методы ходят с нужными params (необязательные null-поля
/// не пишутся), ответы читаются в DTO (enum строками), ошибки канала пробрасываются с данными.
/// </summary>
public class LifecycleStorageApiTests
{
    private const string Status =
        """{"mode":"child","pid":4242,"version":"0.2.0","startedAt":"2026-12-26T10:00:00Z","uptimeMs":90000,"dataDir":"C:\\data","dbPath":"C:\\data\\rharness.db","sessionsLive":1}""";

    private const string Stats =
        """{"dbPath":"C:\\data\\rharness.db","dbSizeBytes":40960,"sessions":{"live":1,"closed":2,"exited":3},"events":123,"oldestEventAt":"2026-11-01T10:00:00Z"}""";

    [Fact]
    public async Task Lifecycle_СтатусВыходХвостПерезапуск()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.SupervisorStatus, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(Status)));
            s.On(Methods.SupervisorShutdown, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element("""{"closedSessions":1,"exitCode":0}""")));
            s.On(Methods.SupervisorRestart, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element("""{"restartSupported":false,"reason":"child mode"}""")));
            s.On(Methods.SupervisorLogsTail, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element("""{"lines":["a","b"]}""")));
        });
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var status = await client.Lifecycle.StatusAsync(ClientTest.Ct);
        Assert.Equal((SupervisorMode.Child, 4242, "0.2.0", 90000L, 1), (status.Mode, status.Pid, status.Version, status.UptimeMs, status.SessionsLive));
        Assert.True(ClientTest.SameJson(ClientTest.Element("{}"), ClientTest.Params(supervisor.Request(Methods.SupervisorStatus))));

        await client.Lifecycle.ShutdownAsync(ct: ClientTest.Ct);
        Assert.Equal("""{}""", ParamsText(supervisor, Methods.SupervisorShutdown)); // null graceMs не пишется
        var bye = await client.Lifecycle.ShutdownAsync(graceMs: 1500, ct: ClientTest.Ct);
        Assert.Equal((1, 0), (bye.ClosedSessions, bye.ExitCode));
        Assert.Equal("""{"graceMs":1500}""", ParamsText(supervisor.Requests.Last(r => r.Method == Methods.SupervisorShutdown)));

        var restart = await client.Lifecycle.RestartAsync(ClientTest.Ct);
        Assert.False(restart.RestartSupported);

        var tail = await client.Lifecycle.LogsTailAsync(ct: ClientTest.Ct);
        Assert.Equal(["a", "b"], tail.Lines);
        Assert.Equal("""{}""", ParamsText(supervisor, Methods.SupervisorLogsTail));
        await client.Lifecycle.LogsTailAsync(20, ClientTest.Ct);
        Assert.Equal("""{"lines":20}""", ParamsText(supervisor.Requests.Last(r => r.Method == Methods.SupervisorLogsTail)));
    }

    [Fact]
    public async Task Lifecycle_ОшибкаКанала_Пробрасывается()
    {
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.SupervisorLogsTail, r => RpcMessage.Failure(r.Id!.Value,
            new RpcError((int)RpcErrorCode.InvalidParams, "Invalid params", ClientTest.Element("""{"field":"lines","reason":"outOfRange"}""")))));
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var error = await Assert.ThrowsAsync<RpcException>(() => client.Lifecycle.LogsTailAsync(0, ClientTest.Ct));
        Assert.Equal((int)RpcErrorCode.InvalidParams, error.Code);
        Assert.Contains("\"lines\"", error.Details!.Value.GetRawText());
    }

    [Fact]
    public async Task Storage_СтатистикаЧисткаЭкспортВакуумОчистка()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.StorageStats, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(Stats)));
            s.On(Methods.StoragePrune, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element("""{"deletedSessions":3,"deletedEvents":6,"dryRun":true}""")));
            s.On(Methods.StorageExport, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element("""{"path":"C:\\data\\exports\\s_1-2026-12-26.jsonl","events":42}""")));
            s.On(Methods.StorageVacuum, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
            s.On(Methods.StorageClear, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element("""{"deletedSessions":9,"deletedEvents":99}""")));
        });
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var stats = await client.Storage.StatsAsync(ClientTest.Ct);
        Assert.Equal((40960L, (1, 2, 3), 123L, new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc)), (stats.DbSizeBytes, (stats.Sessions.Live, stats.Sessions.Closed, stats.Sessions.Exited), stats.Events, stats.OldestEventAt));

        var dry = await client.Storage.PruneAsync(7, dryRun: true, ct: ClientTest.Ct);
        Assert.Equal((3, 6L, true), (dry.DeletedSessions, dry.DeletedEvents, dry.DryRun));
        Assert.Equal("""{"olderThanDays":7,"dryRun":true}""", ParamsText(supervisor, Methods.StoragePrune));

        var export = await client.Storage.ExportAsync("s_1", ClientTest.Ct);
        Assert.Equal((42, "exports"), (export.Events, Path.GetFileName(Path.GetDirectoryName(export.Path)!)));
        Assert.Equal("""{"sessionId":"s_1"}""", ParamsText(supervisor, Methods.StorageExport));

        Assert.NotNull(await client.Storage.VacuumAsync(ClientTest.Ct));
        Assert.True(ClientTest.SameJson(ClientTest.Element("{}"), ClientTest.Params(supervisor.Request(Methods.StorageVacuum))));

        // подтверждение — явное поле: без него супервизор ответит -32602 (проверено в тестах реестра); клиент шлёт как есть
        await client.Storage.ClearAsync(ct: ClientTest.Ct);
        Assert.Equal("""{"confirm":false}""", ParamsText(supervisor.Request(Methods.StorageClear)));
        var cleared = await client.Storage.ClearAsync(confirm: true, ct: ClientTest.Ct);
        Assert.Equal((9, 99L), (cleared.DeletedSessions, cleared.DeletedEvents));
        Assert.Equal("""{"confirm":true}""", ParamsText(supervisor.Requests.Last(r => r.Method == Methods.StorageClear)));
    }

    /// <summary>Сырой JSON params — порядок свойств как пишет DTO (camelCase, null-поля опущены).</summary>
    private static string ParamsText(FakeSupervisor supervisor, string method) => ParamsText(supervisor.Request(method));

    private static string ParamsText(RpcMessage request) => request.Params!.Value.GetRawText();
}
