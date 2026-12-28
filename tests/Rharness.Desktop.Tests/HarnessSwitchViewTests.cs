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
public sealed class HarnessSwitchViewTests : HeadlessTest
{
    private const string Catalog =
        """{"harnesses":[{"name":"claude","title":"Claude Code","version":"2.1.354"},{"name":"codex","title":"Codex","version":"0.50.0"}]}""";

    private const string CodexNotInstalled =
        """{"harnesses":[{"name":"claude","state":"installed","installedVersion":"2.1.354","path":"C:\\h\\claude.cmd","capabilities":["thinking"]},{"name":"codex","state":"notInstalled","capabilities":[]}]}""";

    private const string CodexInstalled =
        """{"harnesses":[{"name":"claude","state":"installed","installedVersion":"2.1.354","path":"C:\\h\\claude.cmd","capabilities":["thinking"]},{"name":"codex","state":"installed","installedVersion":"0.50.0","path":"C:\\h\\codex.cmd","capabilities":["fileEdit"]}]}""";

    private const string MixedAccounts =
        """{"accounts":[{"id":"claude:oauth","harness":"claude","name":"Claude Code (OAuth)","kind":"native","source":"config","status":"valid"},{"id":"zai-codex","harness":"codex","name":"Z.ai (codex)","kind":"apiKey","status":"valid"}]}""";

    private const string MixedList =
        """{"sessions":[{"sessionId":"s_claude","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet","state":"idle","waitingForApproval":false,"createdAt":"2026-12-26T09:00:00.000Z","title":"План","projectId":"p_1"},{"sessionId":"s_codex","harness":"codex","accountId":"zai-codex","projectPath":"C:\\work\\app","model":"gpt-5-codex","state":"idle","waitingForApproval":false,"createdAt":"2026-12-26T10:00:00.000Z","title":"Codex сессия","projectId":"p_1"}]}""";

    private const string OneProject =
        """{"projects":[{"id":"p_1","name":"Мой app","path":"C:\\work\\app","createdAt":"2026-12-26T08:00:00.000Z"}]}""";

    private static JsonElement Element(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static T Params<T>(RpcMessage request, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type) =>
        JsonSerializer.Deserialize(request.Params ?? RpcMessage.EmptyObject, type)!;

    private static string HarnessOf(RpcMessage request) => Params<DefaultsGetParams>(request, ProtocolJson.Wire.DefaultsGetParams).Harness;

    private static FakeSupervisor Supervisor(Action<FakeSupervisor> extra) => SessionScenario.Supervisor(fake =>
    {
        fake.On(Methods.HarnessesCatalog, Catalog);
        fake.On(Methods.AccountsList, MixedAccounts);
        fake.On(Methods.DefaultsGet, request => RpcMessage.Success(request.Id!.Value, Element(HarnessOf(request) == "codex"
            ? """{"harness":"codex","accountId":"zai-codex","model":"gpt-5-codex"}"""
            : """{"harness":"claude"}""")));
        extra(fake);
    });

    private static ChoiceChip HarnessChip(Visual composer) =>
        (ChoiceChip)composer.Find<Chip>(chip => chip.DataContext is ChipViewModel { Label: "Харнес" })!;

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
