using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>
/// R0.3: <c>project/*</c> (проекты сайдбара), <c>session/archive</c>, <c>session/list</c> с <c>includeArchived</c>,
/// <c>SessionInfo</c> с <c>archived</c>/<c>projectId</c> (старые ответы читаются), <c>supervisorName</c> в handshake.
/// </summary>
public class ProjectDtoTests
{
    [Fact]
    public void ProjectInfo_ИList_Roundtrip()
    {
        const string json =
            """{"projects":[{"id":"p_7f3a","name":"rharness","path":"C:\\work\\rharness","createdAt":"2026-12-26T10:00:00.000Z"},{"id":"p_9","name":"site","path":"C:\\work\\site","createdAt":"2026-12-26T10:01:00.000Z","archivedAt":"2026-12-26T11:00:00.000Z"}]}""";

        Json.RoundtripIsEquivalent(json, ProtocolJson.Wire.ProjectListResult);
        var list = JsonSerializer.Deserialize(json, ProtocolJson.Wire.ProjectListResult)!;
        Assert.Equal(("rharness", "C:\\work\\rharness", (DateTime?)null), (list.Projects[0].Name, list.Projects[0].Path, list.Projects[0].ArchivedAt));
        Assert.NotNull(list.Projects[1].ArchivedAt);
    }

    [Fact]
    public void Project_Параметры_Roundtrip_ИИменаМетодов()
    {
        Json.RoundtripIsEquivalent("""{"path":"C:\\work\\app"}""", ProtocolJson.Wire.ProjectCreateParams);
        Json.RoundtripIsEquivalent("""{"path":"C:\\work\\app","name":"Мой проект"}""", ProtocolJson.Wire.ProjectCreateParams);
        Json.RoundtripIsEquivalent("""{"projectId":"p_1","name":"Новое"}""", ProtocolJson.Wire.ProjectRenameParams);
        Json.RoundtripIsEquivalent("""{"projectId":"p_1"}""", ProtocolJson.Wire.ProjectRemoveParams);
        Assert.Equal(("project/list", "project/create", "project/rename", "project/remove", "session/archive"),
            (Methods.ProjectList, Methods.ProjectCreate, Methods.ProjectRename, Methods.ProjectRemove, Methods.SessionArchive));
        Assert.Equal(-32017, (int)RpcErrorCode.ProjectUnknown);
    }

    [Fact]
    public void SessionList_IncludeArchived_ПишетсяВсегда_Archive_Roundtrip()
    {
        Assert.Equal("""{"includeArchived":false}""", JsonSerializer.Serialize(new SessionListParams(), ProtocolJson.Wire.SessionListParams));
        Assert.Equal("""{"includeArchived":true}""", JsonSerializer.Serialize(new SessionListParams(true), ProtocolJson.Wire.SessionListParams));
        Assert.True(JsonSerializer.Deserialize("""{"includeArchived":true}""", ProtocolJson.Wire.SessionListParams)!.IncludeArchived);
        Assert.False(JsonSerializer.Deserialize("""{}""", ProtocolJson.Wire.SessionListParams)!.IncludeArchived); // старый вызов — без архива

        Json.RoundtripIsEquivalent("""{"sessionId":"s_1","archived":true}""", ProtocolJson.Wire.SessionArchiveParams);
        var unarchive = JsonSerializer.Deserialize("""{"sessionId":"s_1","archived":false}""", ProtocolJson.Wire.SessionArchiveParams)!;
        Assert.Equal(("s_1", false), (unarchive.SessionId, unarchive.Archived));
    }

    [Fact]
    public void SessionInfo_ArchivedИProjectId_СтарыйОтветЧитается()
    {
        const string json =
            """{"sessionId":"s_9","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":null,"state":"exited","waitingForApproval":false,"createdAt":"2026-12-21T13:00:00.000Z","endReason":"closed","archived":true,"projectId":"p_1"}""";

        var info = JsonSerializer.Deserialize(json, ProtocolJson.Wire.SessionInfo)!;
        Assert.Equal((true, "p_1"), (info.Archived, info.ProjectId));
        Json.RoundtripIsEquivalent(
            """{"sessionId":"s_9","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","state":"exited","waitingForApproval":false,"createdAt":"2026-12-21T13:00:00.000Z","endReason":"closed","archived":true,"projectId":"p_1"}""",
            ProtocolJson.Wire.SessionInfo);

        var old = JsonSerializer.Deserialize(
            """{"sessionId":"s_1","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet","state":"idle","waitingForApproval":false,"createdAt":"2026-12-21T13:00:00.000Z"}""",
            ProtocolJson.Wire.SessionInfo)!;
        Assert.Equal((false, (string?)null), (old.Archived, old.ProjectId));
    }

    [Fact]
    public void InitializeResult_SupervisorName_Необязательное()
    {
        Json.RoundtripIsEquivalent(
            """{"protocolVersion":"1","supervisorVersion":"0.3.0","encoding":"json","capabilities":[],"supervisorName":"Этот компьютер"}""",
            ProtocolJson.Wire.InitializeResult);
        var hello = JsonSerializer.Deserialize("""{"protocolVersion":"1","supervisorVersion":"0.3.0","encoding":"json","capabilities":[]}""", ProtocolJson.Wire.InitializeResult)!;
        Assert.Null(hello.SupervisorName);
    }
}
