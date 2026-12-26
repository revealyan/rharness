using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Storage;
using Rharness.Supervisor.Tests.Harnesses;
using Rharness.Supervisor.Tests.Sessions;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// Регистрация <c>storage/*</c> в реестре (R0.8c): без блока — заглушки NOT_SUPPORTED, с администратором на временном
/// SQLite — настоящие обработчики (stats, prune dryRun, vacuum), обязательные поля и подтверждение — -32602,
/// незнакомая сессия экспорта — -32010.
/// </summary>
public class SupervisorMethodsStorageTests : IDisposable
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "rharness-storage-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // файл ещё держит ОС — не предмет теста
        }
    }

    [Fact]
    public async Task БезБлока_ВсеПятьМетодов_NotSupported()
    {
        var router = await new ResourcesTestSetup().InitializedRouterAsync();

        foreach (var method in SupervisorMethods.StorageMethodNames)
        {
            var response = await router.CallAsync(2, method);
            Assert.Equal((int)RpcErrorCode.NotSupported, response!.Error!.Code);
            Assert.Contains($"\"feature\":\"{method}\"", response.Error.Data!.Value.GetRawText());
        }

        Assert.Equal(5, SupervisorMethods.StorageMethodNames.Length);
    }

    [Fact]
    public async Task СБлоком_StatsPruneDryRunVacuum_ИОшибкиПараметров()
    {
        var setup = new ResourcesTestSetup();
        using var store = SqliteSessionStore.Open(new FakePathProvider(_root));
        var admin = new StorageAdmin(store, _root, new SystemFileSystem());
        var router = SupervisorMethods.CreateRouter(setup.Sessions.Manager, setup.Accounts, setup.HarnessMethods, setup.Detector.Detector, null,
            services: new SupervisorServices(SupervisorLifecycle.Ephemeral(setup.Sessions.Manager), admin));
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var stats = await router.CallAsync(2, Methods.StorageStats);
        Assert.Null(stats!.Error);
        var statsResult = stats.Result(ProtocolJson.Wire.StorageStatsResult);
        Assert.Equal(store.DatabaseFile, statsResult.DbPath);
        Assert.Equal((0, 0, 0), (statsResult.Sessions.Live, statsResult.Sessions.Closed, statsResult.Sessions.Exited));

        var prune = await router.CallAsync(3, Methods.StoragePrune, """{"olderThanDays":30,"dryRun":true}""");
        Assert.Null(prune!.Error);
        var pruned = prune.Result(ProtocolJson.Wire.StoragePruneResult);
        Assert.Equal((0, 0L, true), (pruned.DeletedSessions, pruned.DeletedEvents, pruned.DryRun));

        var vacuum = await router.CallAsync(4, Methods.StorageVacuum);
        Assert.Null(vacuum!.Error);

        foreach (var (method, parms, field) in new[]
        {
            (Methods.StoragePrune, "{}", "olderThanDays"),
            (Methods.StoragePrune, """{"olderThanDays":0}""", "olderThanDays"),
            (Methods.StorageClear, "{}", "confirm"),
            (Methods.StorageClear, """{"confirm":false}""", "confirm"),
            (Methods.StorageExport, "{}", "sessionId"),
        })
        {
            var response = await router.CallAsync(5, method, parms);
            Assert.Equal((int)RpcErrorCode.InvalidParams, response!.Error!.Code);
            Assert.Contains($"\"field\":\"{field}\"", response.Error.Data!.Value.GetRawText());
        }

        var export = await router.CallAsync(6, Methods.StorageExport, """{"sessionId":"s_nope"}""");
        Assert.Equal((int)RpcErrorCode.SessionNotFound, export!.Error!.Code);
    }
}
