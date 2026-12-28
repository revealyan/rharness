using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Rharness.Desktop.Controls;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Композер (кадр H, features 10.1, 10.2): ряд чипов одной строкой (значения без подписей, пустые скрыты, «⋯»), Enter — отправка, «Прервать» пока идёт ход.</summary>
public sealed class ComposerViewTests : HeadlessTest
{
    [Fact]
    public async Task Chips_render_one_row_values_only_hide_empty_and_selection_goes_to_view_model()
    {
        var supervisor = SessionScenario.Supervisor(fake => fake.On(Methods.HarnessesStatus, SessionScenario.TwoHarnessesInstalled));
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = SessionScenario.DraftWithProject(app);
            window.UpdateLayout();
            var composer = window.Find<ComposerView>()!;
            // в черновике ряд: проект · харнес · аккаунт (модель пуста — придёт в init-ответе; права — под «⋯», лимит ряда 3) + «этот ПК»;
            // пустые («Ветка», «Усилие», «Модель») в дереве отсутствуют
            Assert.Equal(["Проект", "Харнес", "Аккаунт"], Labels(composer));
            Assert.Contains(composer.All<Chip>(), chip => chip.DisplayText == "этот ПК"); // одна машина — статичный чип
            Assert.Null(ChipOf(composer, "Модель"));
            Assert.Null(ChipOf(composer, "Ветка"));
            Assert.Null(ChipOf(composer, "Усилие"));
            Assert.Null(ChipOf(composer, "Права"));
            Assert.True(More(composer).IsEffectivelyVisible);
            // в ряду — значения (кадр H); подпись скрыта и уходит в подсказку
            var harnessChip = ChipOf(composer, "Харнес")!;
            Assert.Equal("Claude Code", harnessChip.DisplayText); // заголовок харнеса (HarnessNames, R0.11b); в спеке — claude
            Assert.Null(harnessChip.Label);
            Assert.Equal("Харнес: Claude Code", ToolTip.GetTip(harnessChip));
            Assert.IsType<ChoiceChip>(harnessChip);
            Assert.Equal(28, harnessChip.Height);
            Assert.Equal("Claude Code (OAuth)", ChipOf(composer, "Аккаунт")!.DisplayText);
            Assert.Equal("app", ChipOf(composer, "Проект")!.DisplayText); // путь → имя папки
            Assert.Equal("Проект: C:\\work\\app" + Environment.NewLine + "Папка проекта — станет рабочей папкой харнеса",
                ToolTip.GetTip(ChipOf(composer, "Проект")!)); // полный путь и подсказка — в тултипе
            window.Snapshot("home-composer");

            // выбор из списка → view-model; изменение в view-model → текст чипа
            var harness = Assert.IsType<ChoiceChip>(harnessChip);
            harness.SelectedValue = "codex";
            Assert.Equal("codex", session.Composer.Harness.SelectedValue);
            Assert.Null(session.Composer.Account.SelectedValue); // аккаунты — этого харнеса (R0.11b): Codex-аккаунта нет, чип пуст и «Права» переехала в ряд
            harness.SelectedValue = "claude"; // вернулись — аккаунт Claude подставился, ряд как был
            Assert.Equal("claude:oauth", session.Composer.Account.SelectedValue);
            window.UpdateLayout();
            // права — под «⋯»: открываем, выбираем в списке — view-model подобрал тип, текст чипа обновился
            var overflowWindow = TopLevel.GetTopLevel(window.OpenFlyout(More(composer)))!;
            overflowWindow.UpdateLayout();
            var permission = Assert.IsType<ChoiceChip>(ChipOf(overflowWindow as Visual, "Права"));
            permission.SelectedValue = "Plan";
            Assert.Equal(PermissionMode.Plan, session.Composer.Permission.Selected!.Value);
            session.Composer.Permission.Selected = ComposerViewModel.Modes.First(mode => mode.Value == PermissionMode.BypassPermissions);
            Assert.Equal("без вопросов", permission.DisplayText);
            window.Snapshot("home-composer", overflowWindow);
            More(composer).Flyout!.Hide(); // попап закрыт — не мешает клику по кнопке отправки

            // сессия стартовала: ряд харнес · аккаунт · модель (проект — в шапке чата, права — под «⋯»); чипы только показывают спеку
            session.Composer.Text = "Привет";
            SessionScenario.ClickSend(window, session);
            await Ui.UntilAsync(() => session.SessionId == "s_1");
            await Ui.SettleAsync(app);
            window.UpdateLayout();
            window.UpdateLayout(); // контейнеры чипов ряда пересоздаются после смены состава
            composer = window.Find<ComposerView>()!;
            Assert.Equal(["Харнес", "Аккаунт", "Модель"], Labels(composer));
            Assert.Null(ChipOf(composer, "Права"));
            Assert.Null(ChipOf(composer, "Проект"));
            Assert.Equal("claude-sonnet-4-5", ChipOf(composer, "Модель")!.DisplayText);
            Assert.True(More(composer).IsEffectivelyVisible);
            Assert.All(composer.All<Chip>().Where(chip => chip.DisplayText != "этот ПК"), chip => Assert.False(chip.IsEnabled));
            window.Snapshot("home-overflow");

            // «⋯» открывает список остальных — права и проект там
            var popupWindow = TopLevel.GetTopLevel(window.OpenFlyout(More(composer)))!;
            popupWindow.UpdateLayout();
            Assert.Equal("правки разрешены", ChipOf(popupWindow as Visual, "Права")!.DisplayText); // права — как их понял харнес (init-ответ)
            Assert.Equal("app", ChipOf(popupWindow as Visual, "Проект")!.DisplayText);
            window.Snapshot("home-overflow", popupWindow);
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
            var interrupt = window.Find<Button>(button => button.Command == session.InterruptCommand && button.IsEffectivelyVisible)!; // иконка стоп + «Прервать»
            Assert.NotNull(interrupt);
            Assert.False(window.Button(session.SendCommand).IsEffectivelyVisible);
            window.Snapshot("home-running");

            window.Click(interrupt);
            await supervisor.WaitFor(Methods.SessionInterrupt);
        });
    }

    /// <summary>Подписи чипов спеки в ряду по порядку (DataContext — ChipViewModel); «этот ПК» не в счёт.</summary>
    private static string[] Labels(Visual composer) =>
        composer.All<Chip>(chip => chip.DataContext is ChipViewModel)
            .Select(chip => ((ChipViewModel)chip.DataContext!).Label).ToArray();

    /// <summary>Чип спеки по подписи его view-model (в ряду подписи нет, поэтому ищем по DataContext); нет — null.</summary>
    private static Chip? ChipOf(Visual composer, string label) =>
        composer.Find<Chip>(chip => chip.DataContext is ChipViewModel model && model.Label == label);

    private static Button More(Visual composer) =>
        composer.Find<Button>(button => ToolTip.GetTip(button) as string == "Ещё")!;
}
