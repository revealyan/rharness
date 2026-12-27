using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Rharness.Desktop.Views;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Главное окно «Стекло» (кадр H): три колонки, пустое состояние, новая сессия → композер, сайдбар «проект › сессии»;
/// сайдбар R0.3 — <c>.Sidebar</c> (дерево, архив, поиск, рейка) и <c>.SidebarActions</c> (переименование, возобновление, меню группы).</summary>
public sealed partial class HomeViewTests : HeadlessTest
{
    [Fact]
    public async Task Home_renders_sidebar_and_empty_state_without_sessions()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, (app, window) =>
        {
            window.UpdateLayout();
            Assert.True(window.Find<HomeView>()!.IsEffectivelyVisible);
            Assert.True(window.Find<SidebarView>()!.IsEffectivelyVisible);
            Assert.True(window.Find<ChatView>()!.IsEffectivelyVisible);
            Assert.True(window.Find<DockView>()!.IsEffectivelyVisible);
            Assert.NotNull(window.VisibleText("Все: 0 · Ждут: 0")); // счётчики сайдбара
            Assert.NotNull(window.VisibleText("Сессий пока нет")); // пустое состояние в центре чата
            Assert.NotNull(window.VisibleText("Нет активной сессии")); // и в колонке панелей
            Assert.False(window.Find<TasksStickerView>()?.IsEffectivelyVisible ?? false); // стикер «Задачи» без сессии не рисуется (живая проверка R0.6b)
            Assert.True(window.Button(app.OpenSettingsCommand).IsEffectivelyVisible); // «⚙ Настройки» внизу сайдбара
            window.Snapshot("home-empty");
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task New_session_shows_composer_header_and_transcript()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, (app, window) =>
        {
            window.Click(window.Button(app.Shell!.NewSessionCommand));
            var draft = app.Shell.ActiveSession;
            Assert.NotNull(draft);
            Assert.True(draft!.IsDraft);
            window.UpdateLayout();

            Assert.True(window.Find<ComposerView>()!.IsEffectivelyVisible);
            Assert.True(window.Find<ChatHeaderView>()!.IsEffectivelyVisible);
            Assert.True(window.Find<TranscriptView>()!.IsEffectivelyVisible);
            Assert.NotNull(window.VisibleText("Новая сессия")); // имени ещё нет
            Assert.NotNull(window.Find<TextBox>(box => box.Watermark == "Написать агенту…"));
            Assert.False(window.Button(draft.SendCommand).IsEffectivelyEnabled); // текст пуст
            Assert.Empty(window.All<TextBlock>(text => text.Text == "Сессий пока нет" && text.IsEffectivelyVisible));
            window.Snapshot("home-draft");
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Sidebar_groups_sessions_by_project_and_click_opens_session()
    {
        var supervisor = SessionScenario.Supervisor(fake => fake.On(Methods.SessionList,
            """{"sessions":[{"sessionId":"s_9","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet-4-5","state":"idle","lastEventAt":"2026-12-25T10:00:00Z","waitingForApproval":false,"createdAt":"2026-12-25T09:00:00Z"}]}"""));
        await using var _ = supervisor;
        await WindowAsync(supervisor, (app, window) =>
        {
            window.UpdateLayout();
            Assert.Equal(1, app.Shell!.TotalCount);
            Assert.NotNull(window.VisibleText("Все: 1 · Ждут: 0"));
            Assert.NotNull(window.VisibleText("app")); // группа — имя папки проекта
            var listed = window.Find<Button>(button => button.Classes.Contains("row") && ToolTip.GetTip(button) as string == "claude · sonnet-4-5");
            Assert.NotNull(listed); // строка одной строкой (кадр H): «харнес · модель» — в подсказке
            var row = listed!;
            Assert.Equal(34, row.Height);
            Assert.Null(AccentFill(row)); // не активна — без заливки

            window.Click(row);
            window.UpdateLayout();
            Assert.Equal("s_9", app.Shell.ActiveSession!.SessionId);
            Assert.NotNull(AccentFill(row)); // активная — заливка акцентом во вложенном Border
            var rowTitle = window.Find<TextBlock>(text => text.Text is { } value && value.StartsWith("claude · ") && text.IsEffectivelyVisible);
            Assert.NotNull(rowTitle); // имени нет — «харнес · время создания»
            window.Snapshot("home-listed");
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Group_collapses_and_hides_its_sessions()
    {
        var supervisor = SessionScenario.Supervisor(fake => fake.On(Methods.SessionList,
            """{"sessions":[{"sessionId":"s_9","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":null,"state":"running","lastEventAt":null,"waitingForApproval":false,"createdAt":"2026-12-25T09:00:00Z"}]}"""));
        await using var _ = supervisor;
        await WindowAsync(supervisor, (app, window) =>
        {
            window.UpdateLayout();
            var group = Assert.Single(app.Shell!.Projects);
            var toggle = window.Find<ToggleButton>()!;
            window.Click(toggle);
            Assert.False(group.IsExpanded);
            window.UpdateLayout();
            Assert.False(window.Find<Button>(button => button.Classes.Contains("row"))!.IsEffectivelyVisible);
            return Task.CompletedTask;
        });
    }

    /// <summary>Вложенный Border строки с заливкой выбранной строки (белое 10 %, StekloSelectedBrush) — признак активной строки;
    /// полоска акцента слева всегда в шаблоне, поэтому ищем по прозрачности.</summary>
    private static Border? AccentFill(Control row) =>
        row.Find<Border>(border => border.Background is ISolidColorBrush { Color: var color } && color == Color.Parse("#1AFFFFFF"));
}
