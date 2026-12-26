using System.Text.Json.Serialization.Metadata;
using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>R0.3b: <c>foreign/list|import|forget</c> через фасад — параметры на проводе, результаты разбираются, <c>SessionInfo.source</c> читается.</summary>
public class SessionsForeignTests
{
    private const string ListJson =
        """{"sessions":[{"nativeId":"76033319","projectPath":"C:\\devs","title":"Найти сессию","startedAt":"2026-12-20T10:00:00.123Z","lastAt":"2026-12-20T11:30:00.000Z","messageCount":41,"isSidechain":false,"imported":true,"model":"glm","sizeBytes":179571,"sampled":false}],"importedCount":1}""";

    [Fact]
    public async Task Список_Импорт_Забыть_ПараметрыИРезультаты()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.ForeignList, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(ListJson)));
            s.On(Methods.ForeignImport, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element("""{"sessionId":"s_abc","eventCount":1200,"skippedLines":3,"truncated":true}""")));
            s.On(Methods.ForeignForget, RpcMessage.EmptyObject);
        });
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var list = await client.Sessions.ForeignListAsync("claude", ct: ClientTest.Ct);
        Assert.Equal(1, list.ImportedCount);
        Assert.True(Assert.Single(list.Sessions).Imported);
        Assert.True(ClientTest.SameJson(ClientTest.Element("""{"harness":"claude","includeImported":false}"""), ClientTest.Params(supervisor.Request(Methods.ForeignList))));

        await client.Sessions.ForeignListAsync("claude", includeImported: true, ct: ClientTest.Ct);
        Assert.Contains("\"includeImported\":true", supervisor.Requests.Where(r => r.Method == Methods.ForeignList).Last().Params!.Value.GetRawText());

        var imported = await client.Sessions.ForeignImportAsync("claude", "76033319", ClientTest.Ct);
        Assert.Equal(("s_abc", 1200, 3, true), (imported.SessionId, imported.EventCount, imported.SkippedLines, imported.Truncated));
        Assert.True(ClientTest.SameJson(ClientTest.Element("""{"harness":"claude","nativeId":"76033319"}"""), ClientTest.Params(supervisor.Request(Methods.ForeignImport))));

        await client.Sessions.ForeignForgetAsync("s_abc", ClientTest.Ct);
        Assert.True(ClientTest.SameJson(ClientTest.Element("""{"sessionId":"s_abc"}"""), ClientTest.Params(supervisor.Request(Methods.ForeignForget))));
    }

    [Fact]
    public async Task СписокСессий_SourceImported_Читается_СтарыйОтветБезSourceТоже()
    {
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.SessionList, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
            """{"sessions":[{"sessionId":"s_imp","harness":"claude","accountId":"","projectPath":"C:\\devs","state":"exited","waitingForApproval":false,"createdAt":"2026-12-20T10:00:00.000Z","title":"Найти сессию","source":"imported"},{"sessionId":"s_live","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\devs","state":"running","waitingForApproval":false,"createdAt":"2026-12-20T11:00:00.000Z"}]}"""))));
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var sessions = (await client.Sessions.ListAsync(ClientTest.Ct)).Sessions;
        Assert.Equal(SessionSource.Imported, sessions[0].Source);
        Assert.Null(sessions[1].Source);
    }

    private static T Params<T>(RpcMessage request, JsonTypeInfo<T> typeInfo) =>
        JsonSerializer.Deserialize(ClientTest.Params(request), typeInfo)!;
}
