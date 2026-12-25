using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>
/// R0.5: <c>SessionInfo</c> с новыми необязательными полями (title / parentId / endReason — старые ответы читаются),
/// <c>session/start</c> с <c>resumeSessionId</c>, <c>session/history</c> — страница событий читается union-ом по kind.
/// </summary>
public class SessionHistoryDtoTests
{
    [Fact]
    public void SessionInfo_СтарыйОтветБезНовыхПолей_Читается()
    {
        var info = JsonSerializer.Deserialize(
            """{"sessionId":"s_1","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet","state":"idle","waitingForApproval":false,"createdAt":"2026-12-21T13:00:00.000Z"}""",
            ProtocolJson.Wire.SessionInfo)!;

        Assert.Equal(("s_1", SessionState.Idle, (string?)null, (string?)null, (SessionEndReason?)null), (info.SessionId, info.State, info.Title, info.ParentId, info.EndReason));
    }

    [Fact]
    public void SessionInfo_ЗакрытаяСПолями_Roundtrip()
    {
        const string json =
            """{"sessionId":"s_9","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet","state":"exited","lastEventAt":"2026-12-21T14:00:00.000Z","waitingForApproval":false,"createdAt":"2026-12-21T13:00:00.000Z","title":"План фриланса","parentId":"s_8","endReason":"closed"}""";

        Json.RoundtripIsEquivalent(json, ProtocolJson.Wire.SessionInfo);
        var info = JsonSerializer.Deserialize(json, ProtocolJson.Wire.SessionInfo)!;
        Assert.Equal(("План фриланса", "s_8", SessionEndReason.Closed), (info.Title, info.ParentId, info.EndReason));
    }

    [Fact]
    public void SessionStart_ResumeSessionId_Roundtrip()
    {
        const string json =
            """{"harness":"claude","projectPath":"C:\\work\\app","accountId":"claude:oauth","prompt":"Продолжай","resumeSessionId":"s_8"}""";

        Json.RoundtripIsEquivalent(json, ProtocolJson.Wire.SessionStartParams);
        var parms = JsonSerializer.Deserialize(json, ProtocolJson.Wire.SessionStartParams)!;
        Assert.Equal("s_8", parms.ResumeSessionId);
        Assert.Null(JsonSerializer.Deserialize("""{"harness":"claude"}""", ProtocolJson.Wire.SessionStartParams)!.ResumeSessionId);
    }

    [Fact]
    public void History_СтраницаСобытий_ЧитаетсяUnionПоВиду()
    {
        const string json =
            """{"events":[{"kind":"textDelta","sessionId":"s_7f3a","seq":13,"at":"2026-12-21T14:00:00.456Z","text":"Привет"},{"kind":"toolStart","sessionId":"s_7f3a","seq":14,"at":"2026-12-21T14:00:00.500Z","toolCallId":"tc_1","name":"Read","input":{"file_path":"C:\\\\x"}}],"nextAfterSeq":14}""";

        Json.RoundtripIsEquivalent(json, ProtocolJson.Wire.SessionHistoryResult);
        var page = JsonSerializer.Deserialize(json, ProtocolJson.Wire.SessionHistoryResult)!;
        Assert.Equal(new[] { typeof(TextDeltaEvent), typeof(ToolStartEvent) }, page.Events.Select(e => e.GetType()).ToArray());
        Assert.Equal(14, page.NextAfterSeq);

        var last = JsonSerializer.Deserialize("""{"events":[],"nextAfterSeq":null}""", ProtocolJson.Wire.SessionHistoryResult)!;
        Assert.Empty(last.Events);
        Assert.Null(last.NextAfterSeq);
    }

    [Fact]
    public void HistoryParams_ИRename_Roundtrip()
    {
        Json.RoundtripIsEquivalent("""{"sessionId":"s_1","afterSeq":500}""", ProtocolJson.Wire.SessionHistoryParams);
        Json.RoundtripIsEquivalent("""{"sessionId":"s_1"}""", ProtocolJson.Wire.SessionHistoryParams);
        Json.RoundtripIsEquivalent("""{"sessionId":"s_1","title":"Новое имя"}""", ProtocolJson.Wire.SessionRenameParams);
        Assert.Equal(("session/history", "session/rename"), (Methods.SessionHistory, Methods.SessionRename));
    }
}
