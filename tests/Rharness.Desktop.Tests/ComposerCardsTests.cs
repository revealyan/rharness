using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Rharness.Desktop.Controls;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Композер и колонка карточек (кадр H, features 10.1, 10.4): чипы = спека запуска, Enter — отправка, «Прервать», Изменения, Процесс.</summary>
public sealed class ComposerCardsTests : HeadlessTest
{
    [Fact]
    public async Task Composer_chips_render_disabled_are_dim_and_selection_goes_to_view_model()
    {
        var supervisor = SessionScenario.Supervisor(fake => fake.On(Methods.HarnessesStatus, SessionScenario.TwoHarnessesInstalled));
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = SessionScenario.DraftWithProject(app);
            window.UpdateLayout();
            var composer = window.Find<ComposerView>()!;
            var chips = composer.All<Chip>().ToList();
            Assert.Equal(8, chips.Count); // 7 чипов спеки + «этот ПК»
            // в ряду — значения (кадр H); подпись скрыта, пока есть значение, и уходит в подсказку
            Assert.Equal(("claude", null), (ChipOf(composer, "Харнес").DisplayText, ChipOf(composer, "Харнес").Label));
            Assert.IsType<ChoiceChip>(ChipOf(composer, "Харнес"));
            Assert.Equal("Claude Code (OAuth)", ChipOf(composer, "Аккаунт").DisplayText);
            Assert.Equal("по умолчанию", ChipOf(composer, "Права").DisplayText);
            Assert.Equal("app", ChipOf(composer, "Проект").DisplayText); // путь → имя папки
            Assert.Equal(("", "Модель"), (ChipOf(composer, "Модель").DisplayText, ChipOf(composer, "Модель").Label)); // пусто — подпись
            Assert.Contains(chips, chip => chip.DisplayText == "этот ПК"); // одна машина — статичный чип
            foreach (var label in new[] { "Ветка", "Усилие" }) // в сборке 1 выключены — тусклые, подпись видна (значения нет)
            {
                var chip = ChipOf(composer, label);
                Assert.Equal(label, chip.Label);
                Assert.False(chip.IsEnabled);
                Assert.Equal(0.5, chip.Opacity);
            }

            // выбор из списка → view-model; изменение в view-model → текст чипа
            var harness = Assert.IsType<ChoiceChip>(ChipOf(composer, "Харнес"));
            harness.SelectedValue = "codex";
            Assert.Equal("codex", session.Composer.Harness.SelectedValue);
            var permission = Assert.IsType<ChoiceChip>(ChipOf(composer, "Права"));
            permission.SelectedValue = "Plan";
            Assert.Equal(PermissionMode.Plan, session.Composer.Permission.SelectedValue);
            session.Composer.Permission.Selected = ComposerViewModel.Modes.First(mode => mode.Value == PermissionMode.BypassPermissions);
            Assert.Equal("без вопросов", permission.DisplayText);
            window.Snapshot("home-composer");

            // сессия стартовала — спека ушла, чипы только показывают её
            session.Composer.Text = "Привет";
            SessionScenario.ClickSend(window, session);
            await Ui.UntilAsync(() => session.SessionId == "s_1");
            await Ui.SettleAsync(app);
            window.UpdateLayout();
            Assert.All(composer.All<Chip>().Where(chip => chip.DisplayText != "этот ПК"), chip => Assert.False(chip.IsEnabled));
            Assert.Equal("claude-sonnet-4-5", ChipOf(window.Find<ComposerView>()!, "Модель").DisplayText);
        });
    }

    /// <summary>Чип спеки по подписи его view-model (в ряду подпись скрыта, поэтому ищем по DataContext).</summary>
    private static Chip ChipOf(Visual composer, string label) =>
        composer.Find<Chip>(chip => chip.DataContext is ChipViewModel model && model.Label == label) ?? throw new InvalidOperationException("Нет чипа " + label);

    [Fact]
    public async Task Enter_in_composer_sends_and_running_turns_send_into_interrupt()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = SessionScenario.DraftWithProject(app);
            window.UpdateLayout();
            var input = window.Find<TextBox>(box => box.Watermark == "Написать агенту…")!;
            Assert.True(input.AcceptsReturn);
            Assert.False(window.Button(session.SendCommand).IsEffectivelyEnabled);
            input.Focus();
            window.KeyTextInput("Привет");
            Assert.Equal("Привет", session.Composer.Text); // поле → view-model на каждом изменении
            Assert.True(window.Button(session.SendCommand).IsEffectivelyEnabled);

            window.KeyPress(Key.Return, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            await Ui.UntilAsync(() => session.SessionId == "s_1");
            await Ui.SettleAsync(app);
            Assert.Equal(string.Empty, session.Composer.Text); // перевод строки не вставился, промпт ушёл
            Assert.Contains(session.Transcript.OfType<UserMessageItem>(), item => item.Text == "Привет");
            window.UpdateLayout();
            var interrupt = window.Find<Button>(button => button.Content as string == "■ Прервать");
            Assert.NotNull(interrupt);
            Assert.Same(session.InterruptCommand, interrupt!.Command);
            Assert.False(window.Button(session.SendCommand).IsEffectivelyVisible);
            window.Snapshot("home-running");

            window.Click(interrupt);
            await supervisor.WaitFor(Methods.SessionInterrupt);
        });
    }

    [Fact]
    public async Task Changes_card_lists_files_opens_diff_and_process_card_shows_pid_and_restart()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            supervisor.Event("s_1", 2, "processState", """{"state":"running","pid":48212}""");
            supervisor.Event("s_1", 3, "fileEdit", $$"""{"toolCallId":"tc_2","path":"src/App.cs","addLines":2,"delLines":1,"diff":"{{SessionScenario.AppCsDiff}}"}""");
            supervisor.Event("s_1", 4, "fileEdit", $$"""{"toolCallId":"tc_3","path":"notes.md","addLines":2,"delLines":0,"diff":"{{SessionScenario.NotesDiff}}"}""");
            await Ui.SettleAsync(app);
            window.UpdateLayout();

            var changes = window.Find<ChangesCardView>()!;
            Assert.NotNull(VisibleText(changes, "Изменения"));
            Assert.NotNull(VisibleText(changes, "2 файла +4 −1"));
            Assert.NotNull(VisibleText(changes, "App.cs"));
            Assert.NotNull(VisibleText(changes, "notes.md"));
            Assert.Equal(Color.Parse("#7be394"), ((ISolidColorBrush)VisibleText(changes, "+2")!.Foreground!).Color);
            Assert.Equal(Color.Parse("#ffa8a2"), ((ISolidColorBrush)VisibleText(changes, "−1")!.Foreground!).Color);
            Assert.Null(changes.Find<DiffView>(view => view.IsEffectivelyVisible)); // дифф закрыт до клика

            var row = changes.Find<Button>(button => button.Classes.Contains("row"))!;
            window.Click(row);
            window.UpdateLayout();
            Assert.Same(session.Cards.Changes.Files[0], session.Cards.Changes.SelectedFile);
            var diff = changes.Find<DiffView>(view => view.IsEffectivelyVisible);
            Assert.NotNull(diff);
            Assert.NotNull(VisibleText(diff!, "+\tvar added = 3;"));
            window.Snapshot("home-changes");

            var process = window.Find<ProcessCardView>()!;
            Assert.NotNull(VisibleText(process, "Работает · PID 48212"));
            Assert.NotNull(VisibleText(process, "stderr пусто · супервизор child · stdio"));
            var restart = process.Find<Button>(button => button.Content as string == "Перезапустить")!;
            Assert.Same(session.RestartCommand, restart.Command);
            Assert.True(restart.IsEffectivelyEnabled);
            Assert.NotNull(window.Find<Button>(button => button.Content as string == "+ Карточка"));

            supervisor.Event("s_1", 5, "processState", """{"state":"exited","exitCode":1,"reason":"crash","stderrTail":"boom"}""");
            await Ui.SettleAsync(app);
            window.UpdateLayout();
            Assert.NotNull(VisibleText(process, "Умер · код 1 — crash"));
            Assert.NotNull(VisibleText(process, "boom"));
            Assert.Null(window.Find<Button>(button => button.Content as string == "■ Прервать" && button.IsEffectivelyVisible));
        });
    }

    private static TextBlock? VisibleText(Visual root, string text) =>
        root.Find<TextBlock>(block => block.Text == text && block.IsEffectivelyVisible);
}
