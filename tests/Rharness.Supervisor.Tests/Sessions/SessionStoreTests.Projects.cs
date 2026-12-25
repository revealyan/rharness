using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Проекты сайдбара (R0.3) на настоящем SQLite: CRUD через <see cref="ProjectMethods"/>, имя по умолчанию, путь без
/// учёта регистра, привязка сессии при старте, «убрать из списка» отвязывает сессии (строки остаются), ошибки.</summary>
public partial class SessionStoreTests
{
    private const string OtherProject = @"C:\work\other";

    private static ProjectMethods ProjectMethodsOf(Stored test) => new(test.Store, test.Setup.FileSystem);

    [Fact]
    public async Task Проекты_CRUD_ИмяПоУмолчанию_ПутьБезУчётаРегистра_УбранныйВозвращается()
    {
        using var test = Open(projects: true);
        var methods = ProjectMethodsOf(test);
        var projects = test.Setup.Manager.Projects;

        var created = await methods.CreateAsync(new(Project()), Ct);
        Assert.StartsWith("p_", created.Id);
        Assert.Equal(("app", Project(), (DateTime?)null), (created.Name, created.Path, created.ArchivedAt));

        Assert.Equal(created.Id, projects.FindProjectByPath(@"c:\WORK\app\")!.Id); // NOCASE + без крайних разделителей
        Assert.Equal(created.Id, (await methods.CreateAsync(new(Project(), "Ещё раз"), Ct)).Id); // тот же путь — тот же проект

        await methods.RenameAsync(new(created.Id, "  Мой проект  "), Ct);
        Assert.Equal("Мой проект", (await methods.ListAsync(new(), Ct)).Projects.Single().Name);

        await methods.RemoveAsync(new(created.Id), Ct);
        Assert.Empty((await methods.ListAsync(new(), Ct)).Projects);
        Assert.NotNull(projects.FindProject(created.Id)!.ArchivedAt); // строка осталась — путь можно вернуть
        var restored = await methods.CreateAsync(new(Project(), "Снова"), Ct);
        Assert.Equal((created.Id, "Снова", (DateTime?)null), (restored.Id, restored.Name, restored.ArchivedAt));
    }

    [Fact]
    public async Task Старт_ПривязываетсяКПроектуПоПути_ВнеПроекта_Null()
    {
        using var test = Open(projects: true);
        test.Setup.FileSystem.CreateDirectory(OtherProject);
        await using var manager = test.Setup.Manager;
        var project = await ProjectMethodsOf(test).CreateAsync(new(Project()), Ct);

        var (_, bound) = await test.Setup.StartAsync(prompt: "в проекте", ct: Ct);
        var freeStart = manager.StartAsync(test.Setup.StartParams("вне проекта") with { ProjectPath = OtherProject }, Ct);
        (await test.Setup.Created.Reader.ReadAsync(Ct)).Initialize();
        var free = await freeStart;

        Assert.Equal(project.Id, test.Store.Find(bound.SessionId)!.ProjectId);
        Assert.Null(test.Store.Find(free.SessionId)!.ProjectId);
        Assert.Equal(project.Id, manager.List().Single(s => s.SessionId == bound.SessionId).ProjectId);
    }

    [Fact]
    public async Task УбратьПроект_ОтвязываетСессии_СтрокиОстаются()
    {
        using var test = Open(projects: true);
        await using var manager = test.Setup.Manager;
        var methods = ProjectMethodsOf(test);
        var project = await methods.CreateAsync(new(Project()), Ct);
        var (_, started) = await test.Setup.StartAsync(prompt: "привязанная", ct: Ct);
        await manager.CloseAsync(new(started.SessionId), Ct);

        await methods.RemoveAsync(new(project.Id), Ct);

        var row = test.Store.Find(started.SessionId)!;
        Assert.Null(row.ProjectId);
        Assert.Single(manager.List()); // сессия никуда не делась — «прочая папка»
        await manager.ArchiveAsync(new(started.SessionId, true), Ct); // и её можно архивировать
    }

    [Fact]
    public async Task Проекты_Ошибки_ПапкиНет_IdНезнаком_ИмяПусто()
    {
        using var test = Open(projects: true);
        var methods = ProjectMethodsOf(test);

        var noFolder = await SessionAssert.ErrorOf(methods.CreateAsync(new(@"C:\nope"), Ct));
        Assert.Equal((int)RpcErrorCode.ProjectNotFound, noFolder.Code);
        Assert.Contains("\"projectPath\":\"C:\\\\nope\"", noFolder.Data!.Value.GetRawText());

        var unknown = await SessionAssert.ErrorOf(methods.RenameAsync(new("p_nope", "имя"), Ct));
        Assert.Equal((int)RpcErrorCode.ProjectUnknown, unknown.Code);
        Assert.Contains("\"projectId\":\"p_nope\"", unknown.Data!.Value.GetRawText());
        var unknownRemove = await SessionAssert.ErrorOf(methods.RemoveAsync(new("p_nope"), Ct));
        Assert.Equal((int)RpcErrorCode.ProjectUnknown, unknownRemove.Code);

        var project = await methods.CreateAsync(new(Project()), Ct);
        var emptyName = await SessionAssert.ErrorOf(methods.RenameAsync(new(project.Id, "   "), Ct));
        Assert.Equal((int)RpcErrorCode.InvalidParams, emptyName.Code);
        Assert.Contains("\"field\":\"name\"", emptyName.Data!.Value.GetRawText());
    }
}
