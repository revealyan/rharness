using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Rharness.Desktop.Views;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Главное окно «Стекло» (кадр H): три колонки, пустое состояние, новая сессия → композер, сайдбар «проект › сессии».</summary>
public sealed class HomeViewTests : HeadlessTest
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
            Assert.True(window.Find<CardsView>()!.IsEffectivelyVisible);
            Assert.NotNull(VisibleText(window, "Все: 0 · Ждут: 0")); // счётчики сайдбара
            Assert.NotNull(VisibleText(window, "Сессий пока нет")); // пустое состояние в центре чата
            Assert.NotNull(VisibleText(window, "Нет активной сессии")); // и в колонке карточек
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
            Assert.NotNull(VisibleText(window, "Новая сессия")); // имени ещё нет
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
            Assert.NotNull(VisibleText(window, "Все: 1 · Ждут: 0"));
            Assert.NotNull(VisibleText(window, "app")); // группа — имя папки проекта
            Assert.NotNull(window.Find<TextBlock>(text => text.Text == "claude · sonnet-4-5" && text.IsEffectivelyVisible)); // под именем
            var row = window.Find<Button>(button => button.Classes.Contains("row"))!;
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

    private static TextBlock? VisibleText(TopLevel window, string text) =>
        window.Find<TextBlock>(block => block.Text == text && block.IsEffectivelyVisible);

    /// <summary>Вложенный Border строки с заливкой акцентом на 45 % (StekloAccentFadeBrush) — признак активной строки; полоска акцента слева всегда в шаблоне, поэтому ищем по прозрачности.</summary>
    private static Border? AccentFill(Control row) =>
        row.Find<Border>(border => border.Background is ISolidColorBrush { Color: var color, Opacity: 0.45 } && color == Color.Parse("#7c8cff"));
}
