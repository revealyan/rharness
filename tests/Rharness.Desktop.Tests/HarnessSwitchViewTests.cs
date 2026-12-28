using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Rharness.Client;
using Rharness.Desktop.Controls;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation;
using Rharness.Presentation.Session;
using Rharness.Presentation.Settings;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>
/// R0.11b: чип «Харнес» в композере — меню каталога: Claude Code выбирается, Codex серый «не установлен → Установить» —
/// клик открывает настройки на «Харнесы» и шлёт <c>harnesses/install</c>; после установки Codex в том же черновике — обычный
/// пункт, выбор меняет «Аккаунт» и «Модель». Сайдбар: иконка харнеса в строке, сегменты фильтра «Все · Claude Code · Codex».
/// Снимки r11-harness-chip(-popup), r11-harness-filter.
/// </summary>
public sealed partial class HarnessSwitchViewTests : HeadlessTest
{

    [Fact]
    public async Task ЧипХарнеса_МенюКаталога_СерыйCodex_Установить_Настройки_ПотомВыбор_АккаунтыМодельCodex()
    {
        var installed = false;
        var supervisor = Supervisor(fake =>
        {
            fake.On(Methods.HarnessesStatus, request => RpcMessage.Success(request.Id!.Value, Element(installed ? CodexInstalled : CodexNotInstalled)));
            fake.On(Methods.HarnessesInstall, request =>
            {
                installed = true;
                return RpcMessage.Success(request.Id!.Value, Element("""{"harness":{"name":"codex","state":"installed","installedVersion":"0.50.0","path":"C:\\h\\codex.cmd","capabilities":["fileEdit"]}}"""));
            });
        });
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = SessionScenario.DraftWithProject(app);
            window.UpdateLayout();
            var composer = window.Find<ComposerView>()!;
            var chip = HarnessChip(composer);
            Assert.Equal("Claude Code", chip.DisplayText);
            window.Click(chip);
            Assert.True(chip.IsDropDownOpen);
            var popup = TopLevel.GetTopLevel(chip.MenuItems[0])!;
            popup.UpdateLayout();
            Assert.Equal(2, chip.MenuItems.Count);
            Assert.Equal("Claude Code", chip.MenuItems[0].Header);
            var grey = Assert.IsType<StackPanel>(chip.MenuItems[1].Header);
            Assert.Equal(["Codex", "не установлен → Установить"], grey.Children.OfType<TextBlock>().Select(text => text.Text).ToArray());
            window.Snapshot("r11-harness-chip", popup);

            // серый → установка: настройки, вкладка «Харнесы», harnesses/install {harness: codex}; выбор черновика не изменился
            chip.MenuItems[1].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await supervisor.WaitFor(Methods.HarnessesInstall);
            Assert.Equal("codex", Params<HarnessesInstallParams>(supervisor.Request(Methods.HarnessesInstall), ProtocolJson.Wire.HarnessesInstallParams).Harness);
            Assert.Equal("Claude Code", chip.DisplayText);
            Assert.Equal("claude", session.Composer.Harness.SelectedValue);
            Assert.True(app.IsOnSettings);
            Assert.Equal(app.Settings!.Harnesses, app.Settings.SelectedTab);
            await Ui.UntilAsync(() => app.Settings.Harnesses.Harnesses.Any(item => item.Name == "codex" && item.State == HarnessState.Installed));
            await app.ReadinessRefresh; // установка меняет «готово» → контекст запуска перечитан, в том числе у открытого черновика
            await Ui.Flush();
            Assert.True(session.Composer.Harness.Options[1].IsEnabled); // Codex больше не серый

            // обратно на главную: меню — Codex обычный пункт; выбор → аккаунты и модель Codex
            await app.GoHomeCommand.ExecuteAsync();
            window.UpdateLayout();
            window.Click(chip);
            Assert.True(chip.IsDropDownOpen);
            Assert.Equal("Codex", chip.MenuItems[1].Header);
            chip.MenuItems[1].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal(("codex", "Codex"), (session.Composer.Harness.SelectedValue, chip.DisplayText));
            Assert.Equal(["zai-codex"], session.Composer.Account.Options.Select(option => option.Value).ToArray());
            Assert.Equal("Z.ai (codex)", composer.Find<Chip>(c => c.DataContext is ChipViewModel { Label: "Аккаунт" })!.DisplayText);
            Assert.Equal("gpt-5-codex", session.Composer.Model.Value);
            Assert.False(chip.IsDropDownOpen);
        });
    }

    [Fact]
    public async Task Сайдбар_ИконкаХарнесаВСтроке_СегментыФильтра_КликПрячетЧужие()
    {
        var supervisor = Supervisor(fake =>
        {
            fake.On(Methods.HarnessesStatus, CodexInstalled);
            fake.On(Methods.SessionList, MixedList);
            fake.On(Methods.ProjectList, OneProject);
        });
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            window.UpdateLayout();
            var shell = app.Shell!;
            var filter = window.Find<Border>(border => border.Name == "HarnessFilter")!;
            Assert.True(filter.IsEffectivelyVisible);
            var segments = filter.All<Button>().ToArray();
            Assert.Equal(["Все", "Claude Code", "Codex"], segments.Select(button => Assert.IsType<TextBlock>(button.Content).Text).ToArray());
            Assert.Contains("selected", segments[0].Classes);

            // иконка харнеса в строке: Claude — звезда, Codex — своя
            var claudeRow = window.Row("s_claude");
            var codexRow = window.Row("s_codex");
            Assert.Contains(claudeRow.All<StekloIcon>(), icon => ReferenceEquals(icon.Data, Icon("IconSpark")));
            Assert.DoesNotContain(claudeRow.All<StekloIcon>(), icon => ReferenceEquals(icon.Data, Icon("IconCodex")));
            var codexIcon = codexRow.All<StekloIcon>().First(icon => ReferenceEquals(icon.Data, Icon("IconCodex")));
            Assert.DoesNotContain(codexRow.All<StekloIcon>(), icon => ReferenceEquals(icon.Data, Icon("IconSpark")));
            Assert.Equal("Codex", ToolTip.GetTip(codexIcon));
            window.Snapshot("r11-harness-filter");

            // фильтр: Codex — строка Claude спрятана; «Все» — обе
            window.Click(segments[2]);
            Assert.Equal("codex", shell.HarnessFilter);
            Assert.True(codexRow.IsEffectivelyVisible);
            Assert.False(claudeRow.IsEffectivelyVisible);
            Assert.Contains("selected", segments[2].Classes);
            Assert.DoesNotContain("selected", segments[0].Classes);
            window.Snapshot("r11-harness-filter-codex");
            window.Click(segments[0]);
            Assert.Equal("Все", shell.HarnessFilter);
            Assert.True(claudeRow.IsEffectivelyVisible);
            await Task.CompletedTask;
        });
    }

    private static Geometry? Icon(string key) => Application.Current!.TryGetResource(key, out var value) ? value as Geometry : null;
}
