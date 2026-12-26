using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Rharness.Desktop.Controls;
using Rharness.Desktop.Views;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation;
using Rharness.Presentation.Shell;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>
/// R0.3 — сайдбар в окне: дочерняя строка (отступ 16, линия, шеврон родителя, клик прячет детей), архив внизу, поиск
/// (Ctrl+F — фокус, «Ничего не нашлось»), свёртка до рейки 56 с сохранением раскладки. Логика — ShellViewModelTests.Sidebar.
/// </summary>
public sealed partial class HomeViewTests
{
    /// <summary>Проект «app»: родитель (живая) с дочерней (закрытая, parentId), закрытая «Доработка» и архивная «Старое».</summary>
    private const string SidebarList =
        """{"sessions":[{"sessionId":"s_parent","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet","state":"idle","waitingForApproval":false,"createdAt":"2026-12-26T09:00:00.000Z","lastEventAt":"2026-12-26T10:00:00.000Z","title":"План фриланса","projectId":"p_1"},{"sessionId":"s_child","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet","state":"exited","waitingForApproval":false,"createdAt":"2026-12-26T10:30:00.000Z","lastEventAt":"2026-12-26T10:40:00.000Z","title":"План фриланса","parentId":"s_parent","endReason":"closed","projectId":"p_1"},{"sessionId":"s_old","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet","state":"exited","waitingForApproval":false,"createdAt":"2026-12-25T10:30:00.000Z","lastEventAt":"2026-12-25T10:40:00.000Z","title":"Старое","endReason":"closed","archived":true,"projectId":"p_1"},{"sessionId":"s_fix","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":null,"state":"exited","waitingForApproval":false,"createdAt":"2026-12-26T08:00:00.000Z","lastEventAt":"2026-12-26T08:10:00.000Z","title":"Доработка","endReason":"closed","projectId":"p_1"}]}""";

    private const string SidebarProjects =
        """{"projects":[{"id":"p_1","name":"Мой app","path":"C:\\work\\app","createdAt":"2026-12-26T08:00:00.000Z"}]}""";

    private static FakeSupervisor SidebarSupervisor(Action<FakeSupervisor>? extra = null) => SessionScenario.Supervisor(fake =>
    {
        fake.On(Methods.SessionList, SidebarList);
        fake.On(Methods.ProjectList, SidebarProjects);
        fake.On(Methods.SessionStart, """{"sessionId":"s_new","model":"claude-sonnet-4-5","cwd":"C:\\work\\app","permissionMode":"default","capabilities":[]}""");
        extra?.Invoke(fake);
    });

    [Fact]
    public async Task Child_row_is_indented_with_tree_line_and_chevron_toggles_children()
    {
        var supervisor = SidebarSupervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, (app, window) =>
        {
            var parent = window.Row("s_parent");
            var child = window.Row("s_child");
            Assert.Contains(child.All<Border>(), border => border.Width == 16 && border.IsEffectivelyVisible); // проставка отступа 16
            Assert.Contains(child.All<Border>(), border => border.Width == 1 && border.Height == 22 && border.IsEffectivelyVisible); // вертикальная линия
            Assert.DoesNotContain(parent.All<Border>(), border => border.Width == 16 && border.IsEffectivelyVisible); // своя строка — без отступа
            var chevron = parent.Chevron();
            Assert.NotNull(chevron);
            Assert.True(chevron!.IsEffectivelyVisible);
            Assert.True(child.Chevron() is { IsEffectivelyVisible: false }); // у дочки дочерних нет — шеврона нет
            Assert.Contains("dimmed", child.Classes); // закрытая — притушена
            Assert.DoesNotContain("dimmed", parent.Classes);
            window.Snapshot("r03-sidebar-tree");

            window.Click(chevron);
            Assert.False(app.Shell!.Projects.Single().Sessions.Single(s => s.SessionId == "s_parent").IsExpanded);
            window.UpdateLayout();
            Assert.False(child.IsEffectivelyVisible); // дети спрятаны
            Assert.True(parent.IsEffectivelyVisible);
            Assert.Single(chevron.All<StekloIcon>(), icon => icon.IsEffectivelyVisible); // шеврон «вправо» вместо «вниз»

            // второй быстрый клик — двойной тап: шеврон разворачивает дочек, а не «переименовать» и не «открыть» строку
            window.Click(chevron);
            window.UpdateLayout();
            Assert.True(child.IsEffectivelyVisible);
            Assert.Null(app.Shell.ActiveSession); // шеврон не открывает строку и не переименовывает
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Archive_toggle_shows_archived_rows_dimmed_with_restore_action()
    {
        var supervisor = SidebarSupervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var shell = app.Shell!;
            Assert.Equal(1, shell.ArchivedCount);
            Assert.Null(window.RowOrNull("s_old")); // архивная — не в группах, пока архив выключен
            var toggle = window.Button(shell.ToggleArchiveCommand);
            Assert.NotNull(toggle.Find<TextBlock>(text => text.Text == "Архив (1)" && text.IsEffectivelyVisible));
            window.Click(toggle);
            Assert.True(shell.IsArchiveVisible);
            var archived = window.Row("s_old");
            Assert.True(archived.IsEffectivelyVisible);
            Assert.Contains("dimmed", archived.Classes);
            Assert.Equal("закрыта", shell.Archive.Single().StatusText);
            window.Snapshot("r03-sidebar-archive");

            var menu = window.OpenContextMenu(archived);
            Assert.Null(menu.ItemOrNull("Архивировать")); // архивную не архивируют
            Assert.NotNull(menu.ItemOrNull("Продолжить")); // закрытую можно продолжить и из архива
            TopLevel.GetTopLevel(menu)!.Click(menu.Item("Восстановить"));
            await Ui.UntilAsync(() => shell.ArchivedCount == 0);
            var request = supervisor.Request(Methods.SessionArchive).Params(ProtocolJson.Wire.SessionArchiveParams);
            Assert.Equal(("s_old", false), (request.SessionId, request.Archived));
            window.UpdateLayout();
            Assert.True(window.Row("s_old").IsEffectivelyVisible); // вернулась в группу
            Assert.Empty(shell.Archive);
        });
    }

    [Fact]
    public async Task Archived_child_is_flat_row_in_archive()
    {
        var supervisor = SidebarSupervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var shell = app.Shell!;
            window.Click(window.Button(shell.ToggleArchiveCommand));
            var menu = window.OpenContextMenu(window.Row("s_child")); // закрытая дочка — в архив из меню строки
            TopLevel.GetTopLevel(menu)!.Click(menu.Item("Архивировать"));
            await Ui.UntilAsync(() => shell.ArchivedCount == 2);
            var request = supervisor.Request(Methods.SessionArchive).Params(ProtocolJson.Wire.SessionArchiveParams);
            Assert.Equal(("s_child", true), (request.SessionId, request.Archived));
            window.UpdateLayout();
            var archived = shell.Archive.Single(row => row.SessionId == "s_child");
            Assert.False(archived.IsChild); // архив — плоский список: отступ дочки остаётся в группе проекта
            var row = window.Row("s_child");
            Assert.DoesNotContain(row.All<Border>(), border => border.Width == 16 && border.IsEffectivelyVisible); // без проставки отступа
            Assert.DoesNotContain(row.All<Border>(), border => border.Width == 1 && border.Height == 22 && border.IsEffectivelyVisible); // без линии
            window.Snapshot("r03-sidebar-archive-flat");
        });
    }

    [Fact]
    public async Task Ctrl_f_focuses_search_and_empty_result_shows_nothing_found()
    {
        var supervisor = SidebarSupervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, (app, window) =>
        {
            var shell = app.Shell!;
            var search = window.Find<TextBox>(box => box.Watermark is { } w && w.StartsWith("Поиск"))!;
            window.Click(window.Row("s_parent")); // фокус на строке сайдбара — события клавиатуры всплывают до HomeView
            window.Press(Key.F, RawInputModifiers.Control);
            Assert.True(search.IsFocused); // Ctrl+F — фокус в поле

            search.Text = "дораб";
            Assert.Equal(1, shell.Projects.Single().VisibleCount);
            Assert.False(shell.HasNoResults);
            Assert.True(window.Row("s_fix").IsEffectivelyVisible);
            Assert.False(window.Row("s_parent").IsEffectivelyVisible);

            search.Text = "zzz";
            Assert.True(shell.HasNoResults);
            window.UpdateLayout();
            Assert.NotNull(window.VisibleText("Ничего не нашлось"));
            Assert.Null(window.Find<TextBlock>(text => text.Text == "Мой app" && text.IsEffectivelyVisible)); // группы спрятаны
            window.Snapshot("r03-sidebar-search");

            window.Press(Key.Escape);
            Assert.Equal(string.Empty, shell.SearchText); // Esc — очистить
            Assert.True(window.Row("s_parent").IsEffectivelyVisible);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Collapse_sidebar_to_rail_and_back_saves_layout()
    {
        var layoutStore = new MemoryShellLayoutStore();
        var supervisor = SidebarSupervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, (app, window) =>
        {
            var shell = app.Shell!;
            var columns = window.Find<HomeView>()!.Find<Grid>(grid => grid.Name == "Columns")!;
            Assert.Equal(HomeView.SidebarWidth, columns.ColumnDefinitions[0].Width.Value);
            Assert.False(window.Find<SidebarRailView>()!.IsEffectivelyVisible);

            window.Click(window.Find<Button>(button => button.Name == "ToggleSidebar")!); // «☰» в рамке окна
            Assert.True(shell.Layout.IsSidebarCollapsed);
            Assert.True(layoutStore.Current?.SidebarCollapsed); // переживает перезапуск
            window.UpdateLayout();
            Assert.Equal(HomeView.RailWidth, columns.ColumnDefinitions[0].Width.Value);
            var rail = window.Find<SidebarRailView>()!;
            Assert.True(rail.IsEffectivelyVisible);
            Assert.False(window.Find<TextBox>(box => box.Watermark is { } w && w.StartsWith("Поиск"))!.IsEffectivelyVisible);
            Assert.Single(rail.Find<ItemsControl>(items => items.ItemsSource is not null)!.Items); // точки живых сессий — в рейке (одна живая)
            Assert.NotNull(rail.Find<Button>(button => ToolTip.GetTip(button) as string == "Настройки"));
            window.Snapshot("r03-sidebar-rail");

            window.Click(rail.Find<Button>(button => button.Command == shell.ToggleSidebarCommand)!); // «Развернуть»
            Assert.False(shell.Layout.IsSidebarCollapsed);
            Assert.False(layoutStore.Current?.SidebarCollapsed);
            window.UpdateLayout();
            Assert.Equal(HomeView.SidebarWidth, columns.ColumnDefinitions[0].Width.Value);
            Assert.False(rail.IsEffectivelyVisible);
            return Task.CompletedTask;
        }, layoutStore: layoutStore);
    }
}
