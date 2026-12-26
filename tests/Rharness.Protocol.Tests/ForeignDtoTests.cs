using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>
/// R0.3b: <c>foreign/*</c> — список чужих сессий (с пометкой <c>imported</c>), импорт (результат со счётчиками и
/// <c>truncated</c>), забыть; <c>SessionInfo.source</c> — необязательное, старый ответ без него читается.
/// </summary>
public class ForeignDtoTests
{
    // null-поля на провод не пишутся (как везде в протоколе), bool — всегда; читаются и явные null
    private const string ListJson =
        """{"sessions":[{"nativeId":"76033319-e447-4e24-b8ad-33e21ed2f36f","projectPath":"C:\\devs","title":"Найти сессию сравнения моделей","startedAt":"2026-12-20T10:00:00.123Z","lastAt":"2026-12-20T11:30:00.000Z","messageCount":41,"version":"2.1.229","gitBranch":"main","isSidechain":false,"imported":true,"model":"glm-5.4","sizeBytes":179571,"sampled":false},{"nativeId":"a9010d1c-8f13-4967-bd73-c0953ec9d3fb","projectPath":"C:\\work\\app","startedAt":"2026-12-25T22:06:58.000Z","lastAt":"2026-12-25T22:17:59.000Z","messageCount":400,"isSidechain":false,"imported":false,"sizeBytes":104857600,"sampled":true}],"importedCount":1}""";

    private const string ListWithNulls =
        """{"sessions":[{"nativeId":"a9010d1c","projectPath":"C:\\work\\app","title":null,"startedAt":"2026-12-25T22:06:58.000Z","lastAt":"2026-12-25T22:17:59.000Z","messageCount":400,"version":null,"gitBranch":null,"isSidechain":true,"parentNativeId":"76033319","imported":false,"model":null,"sizeBytes":1,"sampled":false}],"importedCount":0}""";

    [Fact]
    public void List_СтрокиСоСчётчиками_Roundtrip()
    {
        Json.RoundtripIsEquivalent(ListJson, ProtocolJson.Wire.ForeignListResult);
        var list = JsonSerializer.Deserialize(ListJson, ProtocolJson.Wire.ForeignListResult)!;

        Assert.Equal(1, list.ImportedCount);
        Assert.Equal((true, "glm-5.4", false), (list.Sessions[0].Imported, list.Sessions[0].Model, list.Sessions[0].Sampled));
        Assert.Equal((41, "2.1.229", "main", false), (list.Sessions[0].MessageCount, list.Sessions[0].Version, list.Sessions[0].GitBranch, list.Sessions[0].IsSidechain));
        Assert.Equal((null, true, 104857600L), (list.Sessions[1].Title, list.Sessions[1].Sampled, list.Sessions[1].SizeBytes));
    }

    [Fact]
    public void List_ЯвныеНуллы_ИДочкаСРодителем_Читаются()
    {
        var row = JsonSerializer.Deserialize(ListWithNulls, ProtocolJson.Wire.ForeignListResult)!.Sessions[0];
        Assert.Equal((null, null, null, null, true, "76033319"), (row.Title, row.Version, row.GitBranch, row.Model, row.IsSidechain, row.ParentNativeId));
    }

    [Fact]
    public void ListParams_НеобязательныйIncludeImported_НаПроводеВсегда()
    {
        // bool по умолчанию false — пишется как false (как waitingForApproval в SessionInfo)
        Json.RoundtripIsEquivalent("""{"harness":"claude","includeImported":false}""", ProtocolJson.Wire.ForeignListParams);
        var parms = JsonSerializer.Deserialize("""{"harness":"claude","includeImported":true}""", ProtocolJson.Wire.ForeignListParams)!;
        Assert.Equal(("claude", true), (parms.Harness, parms.IncludeImported));
    }

    [Fact]
    public void Import_И_Forget_Roundtrip()
    {
        Json.RoundtripIsEquivalent("""{"harness":"claude","nativeId":"76033319"}""", ProtocolJson.Wire.ForeignImportParams);
        const string result =
            """{"sessionId":"s_abc123","eventCount":1200,"skippedLines":3,"truncated":true}""";
        Json.RoundtripIsEquivalent(result, ProtocolJson.Wire.ForeignImportResult);
        Json.RoundtripIsEquivalent("""{"sessionId":"s_abc123"}""", ProtocolJson.Wire.ForeignForgetParams);
        Assert.Equal(("foreign/list", "foreign/import", "foreign/forget"), (Methods.ForeignList, Methods.ForeignImport, Methods.ForeignForget));
    }

    [Fact]
    public void SessionInfo_Source_Необязательное_СтарыйОтветЧитается()
    {
        var imported = JsonSerializer.Deserialize(
            """{"sessionId":"s_1","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\devs","state":"exited","waitingForApproval":false,"createdAt":"2026-12-20T10:00:00.000Z","title":"Найти сессию","source":"imported"}""",
            ProtocolJson.Wire.SessionInfo)!;
        Assert.Equal((SessionSource.Imported, null), (imported.Source, imported.EndReason));

        var live = JsonSerializer.Deserialize(
            """{"sessionId":"s_2","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\devs","state":"running","waitingForApproval":false,"createdAt":"2026-12-20T10:00:00.000Z"}""",
            ProtocolJson.Wire.SessionInfo)!;
        Assert.Null(live.Source); // старый супервизор поля не шлёт
        Assert.Contains("\"source\":\"live\"", JsonSerializer.Serialize(live with { Source = SessionSource.Live }, ProtocolJson.Wire.SessionInfo));
    }
}
