using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>
/// R0.8c: DTO жизненного цикла, хранения и лимитов — имена методов, enum строками (<c>child</c>, <c>zai</c>, <c>oauth</c>),
/// необязательные поля не пишутся (окна, ошибки, resetsAt, oldestEventAt), время UTC с миллисекундами, roundtrip через контекст канала.
/// </summary>
public class LifecycleStorageUsageDtoTests
{
    [Fact]
    public void ИменаМетодов_КакВСпецификации()
    {
        Assert.Equal("supervisor/status", Methods.SupervisorStatus);
        Assert.Equal("supervisor/shutdown", Methods.SupervisorShutdown);
        Assert.Equal("supervisor/restart", Methods.SupervisorRestart);
        Assert.Equal("supervisor/logs/tail", Methods.SupervisorLogsTail);
        Assert.Equal(["storage/stats", "storage/prune", "storage/export", "storage/vacuum", "storage/clear"],
            [Methods.StorageStats, Methods.StoragePrune, Methods.StorageExport, Methods.StorageVacuum, Methods.StorageClear]);
        Assert.Equal(("accounts/usage", "accounts/usageChanged"), (Methods.AccountsUsage, Methods.AccountsUsageChanged));
    }

    [Fact]
    public void Статус_Roundtrip_РежимСтрокой_ЛогПоУмолчаниюНеПишется()
    {
        const string status =
            """{"mode":"child","pid":4242,"version":"0.2.0","startedAt":"2026-12-26T10:00:00.000Z","uptimeMs":90000,"dataDir":"C:\\data","dbPath":"C:\\data\\rharness.db","sessionsLive":1}""";
        Json.RoundtripIsEquivalent(status, ProtocolJson.Wire.SupervisorStatusResult);
        var parsed = JsonSerializer.Deserialize(status, ProtocolJson.Wire.SupervisorStatusResult)!;
        Assert.Equal((SupervisorMode.Child, 4242, 90000L, (string?)null), (parsed.Mode, parsed.Pid, parsed.UptimeMs, parsed.LogPath));

        Json.RoundtripIsEquivalent("""{"graceMs":1500}""", ProtocolJson.Wire.SupervisorShutdownParams);
        Assert.Null(JsonSerializer.Deserialize("""{}""", ProtocolJson.Wire.SupervisorShutdownParams)!.GraceMs);
        Json.RoundtripIsEquivalent("""{"closedSessions":1,"exitCode":0}""", ProtocolJson.Wire.SupervisorShutdownResult);
        Json.RoundtripIsEquivalent("""{"restartSupported":false,"reason":"child mode"}""", ProtocolJson.Wire.SupervisorRestartResult);
        Json.RoundtripIsEquivalent("""{"lines":20}""", ProtocolJson.Wire.SupervisorLogsTailParams);
        Json.RoundtripIsEquivalent("""{"lines":["a","b"]}""", ProtocolJson.Wire.SupervisorLogsTailResult);
    }

    [Fact]
    public void Хранение_Roundtrip_ЧастиСтатистики_ПустаяБазаБезСтарогоСобытия()
    {
        Json.RoundtripIsEquivalent("""{"olderThanDays":7,"dryRun":true}""", ProtocolJson.Wire.StoragePruneParams);
        Json.RoundtripIsEquivalent("""{"deletedSessions":3,"deletedEvents":6,"dryRun":false}""", ProtocolJson.Wire.StoragePruneResult);
        Json.RoundtripIsEquivalent("""{"sessionId":"s_1"}""", ProtocolJson.Wire.StorageExportParams);
        Json.RoundtripIsEquivalent("""{"path":"C:\\data\\exports\\s_1-2026-12-26.jsonl","events":42}""", ProtocolJson.Wire.StorageExportResult);
        Json.RoundtripIsEquivalent("""{"confirm":false}""", ProtocolJson.Wire.StorageClearParams);
        Json.RoundtripIsEquivalent("""{"deletedSessions":9,"deletedEvents":99}""", ProtocolJson.Wire.StorageClearResult);

        var stats = JsonSerializer.Deserialize(
            """{"dbPath":"C:\\data\\rharness.db","dbSizeBytes":40960,"sessions":{"live":0,"closed":0,"exited":0},"events":0}""",
            ProtocolJson.Wire.StorageStatsResult)!;
        Assert.Null(stats.OldestEventAt);
        Json.RoundtripIsEquivalent(
            """{"dbPath":"C:\\data\\rharness.db","dbSizeBytes":40960,"sessions":{"live":1,"closed":2,"exited":3},"events":123,"oldestEventAt":"2026-11-01T10:00:00.000Z"}""",
            ProtocolJson.Wire.StorageStatsResult);
    }

    [Fact]
    public void Лимиты_Roundtrip_ИсточникСтрокой_НетОконИОшибки_НеПишутся()
    {
        const string zai =
            """{"accountId":"acc_1","fiveHour":{"usedPct":16.4,"resetsAt":"2026-12-29T10:04:30.108Z"},"weekly":{"usedPct":23.3,"resetsAt":"2027-01-04T10:19:17.999Z","utilization":23},"source":"zai","fetchedAt":"2026-12-26T10:00:00.000Z"}""";
        Json.RoundtripIsEquivalent(zai, ProtocolJson.Wire.AccountsUsageResult);
        var parsed = JsonSerializer.Deserialize(zai, ProtocolJson.Wire.AccountsUsageResult)!;
        Assert.Equal((UsageSource.Zai, 16.4, (double?)null, 23.0), (parsed.Source, parsed.FiveHour!.UsedPct, parsed.FiveHour.Utilization, parsed.Weekly!.Utilization));

        var none = JsonSerializer.Deserialize("""{"accountId":"acc_2","source":"none"}""", ProtocolJson.Wire.AccountsUsageResult)!;
        Assert.Equal((UsageSource.None, (UsageWindow?)null, (DateTime?)null, (string?)null), (none.Source, none.FiveHour, none.FetchedAt, none.Error));
        Assert.Equal("""{"accountId":"acc_2","source":"none"}""", JsonSerializer.Serialize(none, ProtocolJson.Wire.AccountsUsageResult));

        var failed = JsonSerializer.Deserialize("""{"accountId":"claude:oauth","source":"oauth","fetchedAt":"2026-12-26T10:00:00.000Z","error":"Нет связи с сервером"}""", ProtocolJson.Wire.AccountsUsageResult)!;
        Assert.Equal(UsageSource.Oauth, failed.Source);
        Json.RoundtripIsEquivalent("""{"accountId":"acc_1","refresh":false}""", ProtocolJson.Wire.AccountsUsageParams); // bool false пишется — как accounts/models
        Json.RoundtripIsEquivalent("""{"accountId":"acc_1","refresh":true}""", ProtocolJson.Wire.AccountsUsageParams);

        Json.RoundtripIsEquivalent($$"""{"accountId":"acc_1","usage":{{zai}}}""", ProtocolJson.Wire.AccountsUsageChangedNotification);
    }
}
