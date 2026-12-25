using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Rharness.Desktop.Controls;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Композер (кадр H, features 10.1, 10.2): чипы = спека запуска, Enter — отправка, «Прервать» пока идёт ход.</summary>
public sealed class ComposerViewTests : HeadlessTest
{
    [Fact]
    public async Task Chips_render_disabled_are_dim_and_selection_goes_to_view_model()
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
                Assert.Equal(0.45, chip.Opacity);
            }

            // выбор из списка → view-model; изменение в view-model → текст чипа
            var harness = Assert.IsType<ChoiceChip>(ChipOf(composer, "Харнес"));
            harness.SelectedValue = "codex";
            Assert.Equal("codex", session.Composer.Harness.SelectedValue);
            var permission = Assert.IsType<ChoiceChip>(ChipOf(composer, "Права"));
            permission.SelectedValue = "Plan";
            Assert.Equal(PermissionMode.Plan, session.Composer.Permission.Selected!.Value); // контрол дал строку — view-model подобрал тип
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

    [Fact]
    public async Task Enter_sends_and_running_turns_send_into_interrupt()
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
            var interrupt = window.Find<Button>(button => button.Command == session.InterruptCommand && button.IsEffectivelyVisible); // иконка + «Прервать»
            Assert.NotNull(interrupt);
            Assert.Same(session.InterruptCommand, interrupt!.Command);
            Assert.False(window.Button(session.SendCommand).IsEffectivelyVisible);
            window.Snapshot("home-running");

            window.Click(interrupt);
            await supervisor.WaitFor(Methods.SessionInterrupt);
        });
    }

    /// <summary>Чип спеки по подписи его view-model (в ряду подпись скрыта, поэтому ищем по DataContext).</summary>
    private static Chip ChipOf(Visual composer, string label) =>
        composer.Find<Chip>(chip => chip.DataContext is ChipViewModel model && model.Label == label) ?? throw new InvalidOperationException("Нет чипа " + label);
}
