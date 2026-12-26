using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>R0.3: <c>project/*</c> и <c>session/archive</c> — методы и params на проводе, result читается в DTO; <c>session/list</c> с архивом.</summary>
public class ProjectsApiTests
{
    private static T Params<T>(RpcMessage request, JsonTypeInfo<T> typeInfo) =>
        JsonSerializer.Deserialize(ClientTest.Params(request), typeInfo)!;

    [Fact]
    public async Task Проекты_МетодыИПараметры()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.ProjectList, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                """{"projects":[{"id":"p_1","name":"app","path":"C:\\work\\app","createdAt":"2026-12-26T10:00:00.000Z"}]}""")));
            s.On(Methods.ProjectCreate, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                """{"id":"p_2","name":"site","path":"C:\\work\\site","createdAt":"2026-12-26T10:01:00.000Z"}""")));
            s.On(Methods.ProjectRename, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
            s.On(Methods.ProjectRemove, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
            s.On(Methods.SessionArchive, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
            s.On(Methods.SessionList, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                """{"sessions":[{"sessionId":"s_1","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"m","state":"exited","waitingForApproval":false,"createdAt":"2026-12-26T10:00:00.000Z","endReason":"closed","archived":true,"projectId":"p_1"}]}""")));
        });
        var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);
        await using var _ = client;

        var listed = await client.Projects.ListAsync(ClientTest.Ct);
        Assert.True(ClientTest.SameJson(ClientTest.Element("{}"), ClientTest.Params(supervisor.Request(Methods.ProjectList))));
        Assert.Equal("app", Assert.Single(listed.Projects).Name);

        var created = await client.Projects.CreateAsync(@"C:\work\site", ct: ClientTest.Ct);
        var create = Params(supervisor.Request(Methods.ProjectCreate), ProtocolJson.Wire.ProjectCreateParams);
        Assert.Equal((@"C:\work\site", (string?)null), (create.Path, create.Name));
        Assert.Equal("p_2", created.Id);
        await client.Projects.CreateAsync(@"C:\work\site", "Мой", ClientTest.Ct);
        Assert.Equal("Мой", Params(supervisor.Requests.Where(r => r.Method == Methods.ProjectCreate).Last(), ProtocolJson.Wire.ProjectCreateParams).Name);

        await client.Projects.RenameAsync("p_2", "Новое", ClientTest.Ct);
        var rename = Params(supervisor.Request(Methods.ProjectRename), ProtocolJson.Wire.ProjectRenameParams);
        Assert.Equal(("p_2", "Новое"), (rename.ProjectId, rename.Name));
        await client.Projects.RemoveAsync("p_2", ClientTest.Ct);
        Assert.Equal("p_2", Params(supervisor.Request(Methods.ProjectRemove), ProtocolJson.Wire.ProjectRemoveParams).ProjectId);

        await client.Sessions.ArchiveAsync("s_1", true, ClientTest.Ct);
        var archive = Params(supervisor.Request(Methods.SessionArchive), ProtocolJson.Wire.SessionArchiveParams);
        Assert.Equal(("s_1", true), (archive.SessionId, archive.Archived));

        var withArchive = await client.Sessions.ListAsync(includeArchived: true, ct: ClientTest.Ct);
        Assert.True(ClientTest.SameJson(ClientTest.Element("""{"includeArchived":true}"""), ClientTest.Params(supervisor.Request(Methods.SessionList))));
        Assert.Equal((true, "p_1"), (Assert.Single(withArchive.Sessions).Archived, withArchive.Sessions[0].ProjectId));
    }
}
