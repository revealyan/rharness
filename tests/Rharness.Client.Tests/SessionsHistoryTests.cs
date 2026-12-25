using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>R0.5: <c>session/history</c> страницами (HistoryAllAsync ходит за всеми), <c>session/rename</c>, <c>resumeSessionId</c> в <c>session/start</c>.</summary>
public class SessionsHistoryTests
{
    private const string Page1 =
        """{"events":[{"kind":"textDelta","sessionId":"s_1","seq":1,"at":"2026-12-21T14:00:00.001Z","text":"Привет"},{"kind":"turnEnd","sessionId":"s_1","seq":2,"at":"2026-12-21T14:00:00.002Z","durationMs":10,"stopReason":"endTurn"}],"nextAfterSeq":2}""";

    private const string Page2 =
        """{"events":[{"kind":"sessionEnd","sessionId":"s_1","seq":3,"at":"2026-12-21T14:00:00.003Z","reason":"closed"}],"nextAfterSeq":null}""";

    [Fact]
    public async Task История_ВсеСтраницыПоПорядку_ПараметрыAfterSeq()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.SessionHistory, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(AfterSeq(r) == 0 ? Page1 : Page2)));
            s.On(Methods.SessionRename, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
            s.On(Methods.SessionStart, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                """{"sessionId":"s_2","model":"m","cwd":"C:\\work\\app","permissionMode":"default","capabilities":["resume"]}""")));
        });
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var page = await client.Sessions.HistoryAsync("s_1", ct: ClientTest.Ct);
        Assert.Equal((2, 2), (page.Events.Length, page.NextAfterSeq));
        Assert.IsType<TextDeltaEvent>(page.Events[0]);

        var all = await client.Sessions.HistoryAllAsync("s_1", ClientTest.Ct);
        Assert.Equal(new long[] { 1, 2, 3 }, all.Select(e => e.Seq).ToArray());
        Assert.Equal(Kinds.SessionEnd, all[^1].Kind);
        var requests = supervisor.Requests.Where(r => r.Method == Methods.SessionHistory).ToList();
        Assert.Equal(3, requests.Count);
        Assert.Equal(new long?[] { null, null, 2 }, requests.Select(r => Params(r, ProtocolJson.Wire.SessionHistoryParams).AfterSeq).ToArray());
        Assert.True(ClientTest.SameJson(ClientTest.Element("""{"sessionId":"s_1"}"""), ClientTest.Params(requests[0]))); // null-поля не пишутся

        await client.Sessions.RenameAsync("s_1", "Новое", ClientTest.Ct);
        var rename = Params(supervisor.Request(Methods.SessionRename), ProtocolJson.Wire.SessionRenameParams);
        Assert.Equal(("s_1", "Новое"), (rename.SessionId, rename.Title));

        await client.Sessions.StartAsync(new SessionStartParams("claude", "C:\\work\\app", "claude:oauth", Prompt: "продолжай", ResumeSessionId: "s_1"), ClientTest.Ct);
        Assert.Contains("\"resumeSessionId\":\"s_1\"", supervisor.Request(Methods.SessionStart).Params!.Value.GetRawText());
    }

    private static long? AfterSeq(RpcMessage request) =>
        JsonSerializer.Deserialize(ClientTest.Params(request), ProtocolJson.Wire.SessionHistoryParams)!.AfterSeq ?? 0;

    private static T Params<T>(RpcMessage request, JsonTypeInfo<T> typeInfo) =>
        JsonSerializer.Deserialize(ClientTest.Params(request), typeInfo)!;
}
