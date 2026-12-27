using Rharness.Client;
using Rharness.Presentation.Session;
using Rharness.Presentation.Shell;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>
/// R0.3 — сайдбар: табы машин (одна, локальная), группы = проекты с именем + «прочие папки», дочерние строки под родителем
/// (отступ 16, сворачиваются), поиск по имени и пути, переименование и «Продолжить» из сайдбара, архив, свёртка с
/// сохранением раскладки, проекты: создать из выбранной папки, переименовать, убрать.
/// </summary>
public partial class ShellViewModelTests
{
    private const string SidebarList =
        """{"sessions":[{"sessionId":"s_parent","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet","state":"idle","waitingForApproval":false,"createdAt":"2026-12-26T09:00:00.000Z","lastEventAt":"2026-12-26T10:00:00.000Z","title":"План фриланса","projectId":"p_1"},{"sessionId":"s_child","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet","state":"exited","waitingForApproval":false,"createdAt":"2026-12-26T10:30:00.000Z","lastEventAt":"2026-12-26T10:40:00.000Z","title":"План фриланса","parentId":"s_parent","endReason":"closed","projectId":"p_1"},{"sessionId":"s_orphan","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","state":"idle","waitingForApproval":false,"createdAt":"2026-12-26T08:00:00.000Z","lastEventAt":"2026-12-26T08:10:00.000Z","parentId":"s_gone"},{"sessionId":"s_site","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\site","state":"running","waitingForApproval":false,"createdAt":"2026-12-26T07:00:00.000Z","lastEventAt":"2026-12-26T09:30:00.000Z","title":"карточки приложения"}]}""";

    private const string Projects =
        """{"projects":[{"id":"p_1","name":"Мой app","path":"C:\\work\\app","createdAt":"2026-12-26T08:00:00.000Z"},{"id":"p_2","name":"empty","path":"C:\\work\\empty","createdAt":"2026-12-26T08:30:00.000Z"}]}""";

    private static FakeSupervisor SidebarSupervisor(Action<FakeSupervisor>? extra = null, string handshake = Handshake) => new(s =>
    {
        s.On(Methods.SessionList, SidebarList);
        s.On(Methods.ProjectList, Projects);
        s.On(Methods.SessionArchive, "{}");
        s.On(Methods.SessionRename, "{}");
        s.On(Methods.SessionHistory, """{"events":[],"nextAfterSeq":null}""");
        s.On(Methods.SessionStart, StartNew);
        s.On(Methods.Initialize, request => FakeSupervisor.Ok(request, handshake));
        extra?.Invoke(s);
    });

    private const string Handshake =
        """{"protocolVersion":"1","supervisorVersion":"0.3.0","encoding":"json","capabilities":[]}""";

    [Fact]
    public async Task ТабыМашин_ОднаЛокальная_ЭтотКомпьютер_ИлиИмяИзHandshake()
    {
        await using var supervisor = SidebarSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var machines = app.Shell!.Machines;
        var local = Assert.Single(machines.Machines);
        Assert.Equal(("local", "Этот компьютер", true, true), (local.Id, local.Name, local.IsConnected, local.IsActive));
        Assert.Same(local, machines.Active);
        machines.Active = new MachineTabViewModel("vps", "VPS"); // не из списка — игнор
        Assert.Same(local, machines.Active);

        await using var named = SidebarSupervisor(handshake: """{"protocolVersion":"1","supervisorVersion":"0.3.0","encoding":"json","capabilities":[],"supervisorName":"Домашний"}""");
        await using var app2 = await PresentationTest.ConnectAsync(named);
        Assert.Equal("Домашний", Assert.Single(app2.Shell!.Machines.Machines).Name);
    }

    [Fact]
    public async Task Группы_ПроектСИменем_ПустойПроектТожеГруппа_ПрочаяПапка_КакРаньше()
    {
        await using var supervisor = SidebarSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var byId = shell.Projects.ToDictionary(group => group.ProjectId ?? group.ProjectPath);
        Assert.Equal(("Мой app", true, 3), (byId["p_1"].Name, byId["p_1"].IsProject, byId["p_1"].Sessions.Count));
        Assert.Equal(("empty", true, 0), (byId["p_2"].Name, byId["p_2"].IsProject, byId["p_2"].Sessions.Count)); // без сессий — всё равно в списке
        Assert.Equal(("site", false, 1), (byId[@"C:\work\site"].Name, byId[@"C:\work\site"].IsProject, byId[@"C:\work\site"].Sessions.Count));
        Assert.Equal(("Мой app", "site", "empty"), (shell.Projects[0].Name, shell.Projects[1].Name, shell.Projects[2].Name)); // последние сверху, пустые — в конце
        Assert.Equal(4, shell.TotalCount);
    }

    [Fact]
    public async Task ПустойПроект_ВиденПослеПоиска_ИщетсяПоИмениПути()
    {
        await using var supervisor = SidebarSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var empty = shell.Projects.First(g => g.ProjectId == "p_2");
        Assert.True(empty.IsVisible); // на старте виден

        shell.SearchText = "фрилан"; // поиск по строкам не должен прятать пустой проект целиком... прячёт: имя не подходит
        Assert.False(empty.IsVisible);
        shell.ClearSearch();
        Assert.True(empty.IsVisible); // живая проверка R0.3: после очистки пустой проект пропадал (Rebuild считал IsVisible по строкам)

        shell.SearchText = "EMPTY"; // по имени проекта — без регистра
        Assert.True(empty.IsVisible);
        Assert.False(shell.HasNoResults);
        shell.SearchText = @"work\empty"; // и по пути
        Assert.True(empty.IsVisible);
        Assert.Equal(0, empty.VisibleCount); // строк в нём нет — только шапка
    }

    [Fact]
    public async Task Дочки_ПодРодителем_Отступ16_РодительВнеСписка_ОбычнаяСтрока_Сворачиваются()
    {
        await using var supervisor = SidebarSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var group = shell.Projects.First(g => g.ProjectId == "p_1");
        Assert.Equal(["s_parent", "s_child", "s_orphan"], group.Sessions.Select(s => s.SessionId).ToArray()); // родитель → его дочка → своя строка
        var (parent, child, orphan) = (group.Sessions[0], group.Sessions[1], group.Sessions[2]);
        Assert.Equal((1, 16, true, false), (child.Depth, child.Indent, child.IsChild, child.IsHidden));
        Assert.Equal((true, false), (parent.HasChildren, parent.IsExpanded is false));
        Assert.Equal((0, 0, false, false, false), (orphan.Depth, orphan.Indent, orphan.IsChild, orphan.HasChildren, orphan.IsHidden)); // родитель в архиве — обычная строка
        Assert.True(child.IsDimmed); // закрытая — тусклая, продолжить можно
        Assert.True(shell.ResumeSessionCommand.CanExecute(child));

        shell.ToggleChildrenCommand.Execute(parent);
        Assert.True(child.IsHidden);
        shell.ToggleChildrenCommand.Execute(parent);
        Assert.False(child.IsHidden);
    }

    [Fact]
    public async Task Поиск_ПоИмениИПути_БезУчётаРегистра_НичегоНеНашлось_ОчисткаВозвращает()
    {
        await using var supervisor = SidebarSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var appGroup = shell.Projects.First(g => g.ProjectId == "p_1");
        var siteGroup = shell.Projects.First(g => g.ProjectId is null);

        shell.SearchText = "ФРИЛАН";
        Assert.True(shell.IsSearching);
        Assert.True(appGroup.IsVisible);
        Assert.False(siteGroup.IsVisible); // «карточки приложения» не подходит
        Assert.False(shell.HasNoResults);
        Assert.Equal(2, appGroup.VisibleCount); // родитель и дочка — обе «План фриланса»; на время поиска дочка распрямлена
        Assert.True(appGroup.Sessions.First(s => s.SessionId == "s_orphan").IsHidden);
        Assert.Equal(0, appGroup.Sessions.First(s => s.SessionId == "s_child").Depth);

        shell.SearchText = "WORK\\site"; // путь проекта — тоже ищем
        Assert.True(siteGroup.IsVisible);
        Assert.False(appGroup.IsVisible);

        shell.SearchText = "zzz";
        Assert.True(shell.HasNoResults);
        Assert.False(siteGroup.IsVisible);

        shell.ClearSearch();
        Assert.False(shell.IsSearching);
        Assert.False(appGroup.Sessions.First(s => s.SessionId == "s_child").IsHidden);
        Assert.Equal(1, appGroup.Sessions.First(s => s.SessionId == "s_child").Depth); // дерево вернулось
    }

    [Fact]
    public async Task ПереименоватьИзСайдбара_ОткрываетСессию_ПравкаИмени_SessionRename_СтрокаОбновлена()
    {
        await using var supervisor = SidebarSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var row = Row(shell, "s_parent");

        shell.RenameSessionCommand.Execute(row);
        var session = shell.ActiveSession!;
        Assert.Same(session, shell.Open(row));
        Assert.True(session.IsRenaming);
        session.TitleEditText = "Кошелёк";
        await session.RenameCommand.ExecuteAsync();

        var parms = PresentationTest.Params(supervisor.Request(Methods.SessionRename), ProtocolJson.Wire.SessionRenameParams);
        Assert.Equal(("s_parent", "Кошелёк"), (parms.SessionId, parms.Title));
        Assert.Equal(("Кошелёк", false), (row.Title, session.IsRenaming));
    }

    /// <summary>R0.5c: <c>session/renamed</c> из канала — имя от модели после первого хода (<c>ai</c>) попадает в строку любой сессии
    /// и в шапку открытой; rename из другого клиента (<c>manual</c>) — то же для закрытой, не открытой строки.</summary>
    [Fact]
    public async Task Renamed_ИзКанала_СтрокаЛюбойСессии_ИШапкаОткрытой()
    {
        await using var supervisor = SidebarSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var parent = Row(shell, "s_parent");
        var child = Row(shell, "s_child");
        var session = shell.Open(parent);

        supervisor.Notify(Methods.SessionRenamed, """{"sessionId":"s_parent","title":"Кошелёк и сметы","source":"ai"}""");
        await PresentationTest.UntilAsync(() => session.Title == "Кошелёк и сметы");
        Assert.Equal("Кошелёк и сметы", parent.Title);
        Assert.Equal("Кошелёк и сметы", parent.TitleText);

        supervisor.Notify(Methods.SessionRenamed, """{"sessionId":"s_child","title":"Дочка из телефона","source":"manual"}""");
        await PresentationTest.UntilAsync(() => child.Title == "Дочка из телефона");
        Assert.Equal("карточки приложения", Row(shell, "s_site").Title); // чужую строку не тронуло
    }

    [Fact]
    public async Task Архив_ШлётSessionArchive_СтрокаВАрхиве_ВосстановитьВозвращаетВГруппу()
    {
        await using var supervisor = SidebarSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var child = Row(shell, "s_child");
        var parent = Row(shell, "s_parent");

        Assert.False(shell.ArchiveCommand.CanExecute(parent)); // живую не архивируем
        Assert.True(shell.ArchiveCommand.CanExecute(child));
        shell.ArchiveCommand.Execute(child);
        await PresentationTest.UntilAsync(() => shell.ArchivedCount == 1);

        var parms = PresentationTest.Params(supervisor.Request(Methods.SessionArchive), ProtocolJson.Wire.SessionArchiveParams);
        Assert.Equal(("s_child", true), (parms.SessionId, parms.Archived));
        Assert.Same(child, Assert.Single(shell.Archive));
        Assert.True(child.IsArchived);
        Assert.Equal(3, shell.TotalCount); // архивная не в счётчике
        Assert.DoesNotContain(child, shell.Projects.First(g => g.ProjectId == "p_1").Sessions);
        Assert.False(parent.HasChildren);

        shell.UnarchiveCommand.Execute(child);
        await PresentationTest.UntilAsync(() => shell.ArchivedCount == 0);
        var restored = PresentationTest.Params(supervisor.Requests.Where(r => r.Method == Methods.SessionArchive).Last(), ProtocolJson.Wire.SessionArchiveParams);
        Assert.Equal(("s_child", false), (restored.SessionId, restored.Archived));
        Assert.Contains(child, shell.Projects.First(g => g.ProjectId == "p_1").Sessions);
        Assert.True(parent.HasChildren);
    }

    [Fact]
    public async Task Свёртка_Переключается_ИСохраняетсяВМагазин()
    {
        await using var supervisor = SidebarSupervisor();
        var store = new MemoryShellLayoutStore();
        var app = new AppViewModel(new FakeSupervisorFactory(supervisor), SynchronousDispatcher.Instance, layoutStore: store);
        await app.ConnectAsync(PresentationTest.Ct);
        await using var _ = app;

        Assert.False(app.Shell!.Layout.IsSidebarCollapsed);
        await app.Shell.ToggleSidebarCommand.ExecuteAsync();
        Assert.True(app.Shell.Layout.IsSidebarCollapsed);
        Assert.True(store.Current?.SidebarCollapsed);

        var reopened = new AppViewModel(new FakeSupervisorFactory(supervisor), SynchronousDispatcher.Instance, layoutStore: store);
        await reopened.ConnectAsync(PresentationTest.Ct);
        await using var __ = reopened;
        Assert.True(reopened.Shell!.Layout.IsSidebarCollapsed); // переживает перезапуск
    }

    [Fact]
    public async Task ПродолжитьИзСайдбара_РежимВозобновления_Отмена_НоваяСессия()
    {
        await using var supervisor = SidebarSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var child = Row(shell, "s_child");

        shell.ResumeSessionCommand.Execute(child);
        var session = shell.ActiveSession!;
        Assert.Same(session, shell.Open(child));
        Assert.True(session.IsResuming);
        session.Composer.Text = "Что я спрашивал?";
        await session.SendCommand.ExecuteAsync();
        var spec = supervisor.Request(Methods.SessionStart).Params!.Value.GetRawText();
        Assert.Contains("\"resumeSessionId\":\"s_child\"", spec);
        Assert.Contains("\"prompt\":\"Что я спрашивал?", spec);

        var parent = Row(shell, "s_parent");
        shell.ResumeSessionCommand.Execute(parent); // закрыть нельзя, но команда просто недоступна
        Assert.False(shell.ResumeSessionCommand.CanExecute(parent));
    }

    [Fact]
    public async Task ОтменаВозобновления_СессияСноваЗакрыта_АктивнаНовая()
    {
        await using var supervisor = SidebarSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var child = Row(shell, "s_child");
        shell.ResumeSessionCommand.Execute(child);
        var session = shell.ActiveSession!;
        Assert.True(session.CancelResumeCommand.CanExecute);

        await session.CancelResumeCommand.ExecuteAsync();
        Assert.Equal((false, SessionState.Exited, true), (session.IsResuming, session.State, session.HasEnded));
        Assert.NotSame(session, shell.ActiveSession);
        Assert.True(shell.ActiveSession!.IsDraft); // «назад к новой сессии»
        Assert.Contains(session, shell.Sessions); // закрытая осталась открытой для чтения
    }

    [Fact]
    public async Task Проекты_СоздатьИзВыбраннойПапки_Переименовать_Убрать_НоваяСессияЗдесь()
    {
        var picker = new FixedFolderPicker(@"C:\work\new");
        await using var supervisor = SidebarSupervisor(s =>
        {
            s.On(Methods.ProjectCreate, """{"id":"p_9","name":"new","path":"C:\\work\\new","createdAt":"2026-12-26T11:00:00.000Z"}""");
            s.On(Methods.ProjectRename, "{}");
            s.On(Methods.ProjectRemove, "{}");
        });
        var app = new AppViewModel(new FakeSupervisorFactory(supervisor), SynchronousDispatcher.Instance, folderPicker: picker);
        await app.ConnectAsync(PresentationTest.Ct);
        await using var _ = app;
        var shell = app.Shell!;

        await shell.AddProjectCommand.ExecuteAsync();
        var group = Assert.Single(shell.Projects, g => g.ProjectId == "p_9");
        Assert.Equal(("new", 0), (group.Name, group.Sessions.Count));
        Assert.Equal(@"C:\work\new", PresentationTest.Params(supervisor.Request(Methods.ProjectCreate), ProtocolJson.Wire.ProjectCreateParams).Path);

        shell.RenameProjectCommand.Execute(group);
        Assert.True(group.IsRenaming);
        group.RenameText = "Проект";
        shell.CommitProjectRenameCommand.Execute(group);
        await PresentationTest.UntilAsync(() => !group.IsRenaming);
        var rename = PresentationTest.Params(supervisor.Request(Methods.ProjectRename), ProtocolJson.Wire.ProjectRenameParams);
        Assert.Equal(("p_9", "Проект"), (rename.ProjectId, rename.Name));
        Assert.Equal("Проект", group.Name);

        shell.NewSessionInGroupCommand.Execute(group);
        Assert.Equal(@"C:\work\new", shell.ActiveSession!.Composer.Project.Value);

        shell.RemoveProjectCommand.Execute(group);
        await PresentationTest.UntilAsync(() => shell.Projects.All(g => g.ProjectId != "p_9"));
        Assert.Equal("p_9", PresentationTest.Params(supervisor.Request(Methods.ProjectRemove), ProtocolJson.Wire.ProjectRemoveParams).ProjectId);
    }

    private sealed class FixedFolderPicker(string path) : IFolderPicker
    {
        public Task<string?> PickFolderAsync() => Task.FromResult<string?>(path);
    }
}
