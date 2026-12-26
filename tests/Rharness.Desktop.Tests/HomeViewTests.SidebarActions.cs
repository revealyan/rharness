using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation.Shell;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>
/// R0.3 — действия сайдбара в окне: «Переименовать» из меню строки → шапка чата в режиме правки (Enter — session/rename);
/// закрытая сессия → композер с «Продолжить сессию» → подсказка возобновления и «Отмена»; меню «⋯» группы — новая сессия
/// здесь, переименование проекта inline (Enter — project/rename). Логика — ShellViewModelTests.Sidebar.
/// </summary>
public sealed partial class HomeViewTests
{
    [Fact]
    public async Task Rename_from_row_menu_opens_header_edit_and_enter_sends_rename()
    {
        var supervisor = SidebarSupervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var row = window.Row("s_fix");
            var menu = window.OpenContextMenu(row);
            Assert.NotNull(menu.ItemOrNull("Продолжить")); // закрытая: продолжить и переименовать
            Assert.NotNull(menu.ItemOrNull("Переименовать"));
            Assert.Null(menu.ItemOrNull("Закрыть")); // живую закрывают, закрытую — нет
            TopLevel.GetTopLevel(menu)!.Click(menu.Item("Переименовать"));
            await Ui.SettleAsync(app);

            var session = app.Shell!.ActiveSession!;
            Assert.Equal("s_fix", session.SessionId);
            Assert.True(session.IsRenaming);
            var header = window.Find<ChatHeaderView>()!;
            Assert.False(header.Find<TextBlock>(text => text.Classes.Contains("title") && text.IsEffectivelyVisible) is not null); // заголовок скрыт
            var box = header.Find<TextBox>(textBox => textBox.Name == "TitleBox")!;
            Assert.True(box.IsEffectivelyVisible);
            await Ui.UntilAsync(() => box.IsFocused); // поле в фокусе (после закрытия попапа), текущее имя выделено
            Assert.Equal("Доработка", box.Text);
            window.Snapshot("r03-header-rename");

            box.Text = "Кошелёк";
            window.Press(Key.Return);
            await Ui.UntilAsync(() => !session.IsRenaming);
            var request = supervisor.Request(Methods.SessionRename).Params(ProtocolJson.Wire.SessionRenameParams);
            Assert.Equal(("s_fix", "Кошелёк"), (request.SessionId, request.Title));
            window.UpdateLayout();
            Assert.NotNull(window.VisibleText("Кошелёк")); // имя в шапке
            Assert.Equal("Кошелёк", app.Shell.Projects.Single().Sessions.Single(s => s.SessionId == "s_fix").Title); // и в строке сайдбара
        });
    }

    [Fact]
    public async Task Closed_session_shows_resume_hint_with_cancel_back_to_new_session()
    {
        var supervisor = SidebarSupervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            window.Click(window.Row("s_child"));
            await Ui.SettleAsync(app);
            var session = app.Shell!.ActiveSession!;
            Assert.Equal(("s_child", Rharness.Protocol.SessionState.Exited), (session.SessionId, session.State));
            var resume = window.Button(session.ResumeCommand);
            Assert.Equal("Продолжить сессию", resume.Find<TextBlock>(text => text.Text == "Продолжить сессию")!.Text);
            Assert.True(resume.IsEffectivelyEnabled); // кнопка доступна
            window.Snapshot("r03-closed-session");

            window.Click(resume);
            Assert.True(session.IsResuming);
            window.UpdateLayout();
            Assert.False(resume.IsEffectivelyVisible); // баннер «Сессия закрыта → Продолжить» ушёл (CanResume уведомляется)
            Assert.NotNull(window.VisibleText("Продолжить сессию: первое сообщение уйдёт как продолжение"));
            Assert.True(window.Find<TextBox>(box => box.Watermark == "Написать агенту…")!.IsEffectivelyVisible); // ввод открыт
            var cancel = window.Button(session.CancelResumeCommand);
            Assert.Equal("Отмена", cancel.Find<TextBlock>(text => text.Text == "Отмена")!.Text);
            window.Snapshot("r03-resume-hint");

            window.Click(cancel);
            Assert.False(session.IsResuming);
            Assert.Equal(Rharness.Protocol.SessionState.Exited, session.State);
            Assert.NotSame(session, app.Shell.ActiveSession); // активна новая сессия
            Assert.True(app.Shell.ActiveSession!.IsDraft);
            await Ui.SettleAsync(app);
            Assert.Equal(0, supervisor.Count(Methods.SessionStart)); // харнес не запускали
        });
    }

    [Fact]
    public async Task Group_menu_new_session_here_and_inline_rename_enter_sends_project_rename()
    {
        var supervisor = SidebarSupervisor(fake => fake.On(Methods.ProjectRename, "{}"));
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var group = app.Shell!.Projects.Single();
            var view = window.Find<SidebarGroupView>(candidate => candidate.DataContext == group)!;
            var more = view.Find<Button>(button => button.Name == "More")!;
            var menu = window.OpenFlyout(more);
            Assert.Equal(["Новая сессия здесь", "Переименовать", "Убрать из списка"],
                menu.All<MenuItem>().Where(item => item.IsEffectivelyVisible).Select(item => item.Header as string).ToArray());
            window.Snapshot("r03-group-menu", TopLevel.GetTopLevel(menu));

            TopLevel.GetTopLevel(menu)!.Click(menu.Item("Новая сессия здесь"));
            await Ui.Flush();
            Assert.True(app.Shell.ActiveSession!.IsDraft);
            Assert.Equal(@"C:\work\app", app.Shell.ActiveSession.Composer.Project.Value);

            menu = window.OpenFlyout(more);
            TopLevel.GetTopLevel(menu)!.Click(menu.Item("Переименовать"));
            await Ui.Flush();
            Assert.True(group.IsRenaming);
            var box = view.Find<TextBox>(textBox => textBox.Name == "RenameBox")!;
            Assert.True(box.IsEffectivelyVisible);
            await Ui.UntilAsync(() => box.IsFocused); // после закрытия меню «⋯»
            Assert.Equal("Мой app", box.Text);
            Assert.Null(view.Find<TextBlock>(text => text.Text == "Мой app" && text.IsEffectivelyVisible)); // заголовок скрыт
            window.Snapshot("r03-group-rename");

            box.Text = "Проект";
            Assert.Equal("Проект", group.RenameText); // поле → модель сразу, Enter коммитит новое имя
            window.Press(Key.Return);
            await Ui.UntilAsync(() => !group.IsRenaming);
            var request = supervisor.Request(Methods.ProjectRename).Params(ProtocolJson.Wire.ProjectRenameParams);
            Assert.Equal(("p_1", "Проект"), (request.ProjectId, request.Name));
            window.UpdateLayout();
            Assert.NotNull(window.VisibleText("Проект"));
        });
    }
}
