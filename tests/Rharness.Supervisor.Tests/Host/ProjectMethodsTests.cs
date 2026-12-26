using System.Text.Json.Nodes;
using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Storage;
using Rharness.Supervisor.Tests.Harnesses;
using Rharness.Supervisor.Tests.Sessions;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// <c>project/*</c> и <c>session/archive</c> в реестре методов (R0.3): имена, типы результата, обязательные поля (-32602),
/// <c>session/list</c> принимает <c>includeArchived</c>; проекты — на настоящем SQLite во временном каталоге.
/// </summary>
public class ProjectMethodsTests : IDisposable
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "rharness-projects-" + Guid.NewGuid().ToString("N"));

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
    public async Task Проекты_ЧерезРоутер_CreateRenameListRemove()
    {
        using var store = SqliteSessionStore.Open(new FakePathProvider(_root));
        var setup = new ResourcesTestSetup();
        var router = SupervisorMethods.CreateRouter(setup.Sessions.Manager, setup.Accounts, setup.HarnessMethods, setup.Detector.Detector,
            projects: new ProjectMethods(store, setup.Sessions.FileSystem));
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var created = (await router.CallAsync(2, Methods.ProjectCreate, """{"path":"C:\\work\\app"}"""))!;
        Assert.Null(created.Error);
        var project = created.Result(ProtocolJson.Wire.ProjectInfo);
        Assert.Equal("app", project.Name);

        var renamed = await router.CallAsync(3, Methods.ProjectRename, $$"""{"projectId":"{{project.Id}}","name":"Мой"}""");
        Assert.Null(renamed!.Error);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{}"""), JsonNode.Parse(renamed.Result!.Value.GetRawText())));

        var listed = (await router.CallAsync(4, Methods.ProjectList))!.Result(ProtocolJson.Wire.ProjectListResult);
        Assert.Equal("Мой", Assert.Single(listed.Projects).Name);

        var sessions = await router.CallAsync(5, Methods.SessionList, """{"includeArchived":true}""");
        Assert.Null(sessions!.Error);
        Assert.Empty(sessions.Result(ProtocolJson.Wire.SessionListResult).Sessions);

        var removed = await router.CallAsync(6, Methods.ProjectRemove, $$"""{"projectId":"{{project.Id}}"}""");
        Assert.Null(removed!.Error);
        Assert.Empty((await router.CallAsync(7, Methods.ProjectList))!.Result(ProtocolJson.Wire.ProjectListResult).Projects);

        var unknown = await router.CallAsync(8, Methods.ProjectRename, """{"projectId":"p_nope","name":"x"}""");
        Assert.Equal((int)RpcErrorCode.ProjectUnknown, unknown!.Error!.Code);
        var noFolder = await router.CallAsync(9, Methods.ProjectCreate, """{"path":"C:\\nope"}""");
        Assert.Equal((int)RpcErrorCode.ProjectNotFound, noFolder!.Error!.Code);
    }

    [Theory]
    [InlineData(Methods.ProjectCreate, "path", """{"name":"x"}""")]
    [InlineData(Methods.ProjectRename, "projectId", """{"name":"x"}""")]
    [InlineData(Methods.ProjectRename, "name", """{"projectId":"p_1"}""")]
    [InlineData(Methods.ProjectRemove, "projectId", "{}")]
    [InlineData(Methods.SessionArchive, "sessionId", """{"archived":true}""")]
    public async Task ПроектыИАрхив_НетОбязательногоПоля_InvalidParams(string method, string field, string parms)
    {
        var router = HostTest.CreateRouter();
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var response = await router.CallAsync(2, method, parms);

        Assert.Equal((int)RpcErrorCode.InvalidParams, response!.Error!.Code);
        Assert.Contains($"\"field\":\"{field}\"", response.Error.Data!.Value.GetRawText());
    }

    [Fact]
    public async Task Архив_НезнакомойСессии_SessionNotFound_СписокБезПараметровБезАрхива()
    {
        var router = HostTest.CreateRouter();
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var response = await router.CallAsync(2, Methods.SessionArchive, """{"sessionId":"s_nope","archived":true}""");
        Assert.Equal((int)RpcErrorCode.SessionNotFound, response!.Error!.Code);

        var list = await router.CallAsync(3, Methods.SessionList);
        Assert.Null(list!.Error); // старый вызов без includeArchived — читается
    }
}
