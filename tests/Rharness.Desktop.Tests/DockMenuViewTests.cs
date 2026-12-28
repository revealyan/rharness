using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Rharness.Desktop.Views;
using Rharness.Desktop.Views.Home;
using Rharness.Desktop.Views.Home.Dock;
using Rharness.Presentation;
using Rharness.Presentation.Shell;

namespace Rharness.Desktop.Tests;

/// <summary>Dock (R0.6b): меню «+ Панель» — галочки видимости, раздел «Закреплено», тусклые «позже»; откреплённая панель — вкладка внизу
/// с поповером; поповер контекста композера (кадр H) — на месте.</summary>
public sealed class DockMenuViewTests : HeadlessTest
{
    [Fact]
    public async Task Plus_menu_toggles_visibility_pins_to_tab_and_lists_later()
    {
        var store = new MemoryShellLayoutStore();
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            await SessionScenario.StartedAsync(app, window);
            var dock = app.Shell!.Dock;
            window.UpdateLayout();
            var button = window.Find<Button>(candidate => candidate.Flyout is DockMenuFlyout { MenuSource: not null } && ToolTip.GetTip(candidate) as string == "Панели: показать, закрепить")!;
            var menu = window.OpenFlyout(button);
            var popup = TopLevel.GetTopLevel(menu)!;
            popup.UpdateLayout();
            var items = menu.All<MenuItem>().ToList();
            Assert.Equal(["Изменения", "Процесс", "Процессы и порты", "Контекст", "Файлы", "Git", "Браузер", "Закреплено", "Изменения", "Процесс", "Процессы и порты", "Контекст", "Файлы", "Git", "Браузер", "Терминал"],
                items.Select(item => TitleOf(item.Header)).ToArray());
            Assert.Equal(2, menu.All<Separator>().Count); // перед «Закреплено» и перед «позже»
            Assert.True(items[0].IsChecked);
            Assert.Equal(MenuItemToggleType.CheckBox, items[0].ToggleType);
            Assert.Equal(MenuItemToggleType.CheckBox, items[8].ToggleType); // «закреплено» — галочки (MenuItem без Separator: 0–6 панели, 7 заголовок)
            Assert.Equal((MenuItemToggleType.CheckBox, false, true), (items[4].ToggleType, items[4].IsChecked, items[4].IsEnabled)); // R0.7b: «Файлы» — рабочий переключатель, выключен по умолчанию
            Assert.Equal((MenuItemToggleType.CheckBox, false, true), (items[6].ToggleType, items[6].IsChecked, items[6].IsEnabled)); // R0.9a: «Браузер» — то же
            Assert.False(items[7].IsEnabled); // заголовок раздела
            Assert.False(items[15].IsEnabled); // «позже»
            Assert.NotNull(menu.All<TextBlock>(text => text.Text == "позже" && text.IsEffectivelyVisible).FirstOrDefault());
            window.Snapshot("r06-dock-menu", popup);

            popup.Click(items[0]); // сняли галочку «Изменения» — меню не закрылось, панель ушла
            await Ui.Flush();
            window.UpdateLayout();
            Assert.False(dock.Panel("changes")!.IsVisible);
            Assert.False(items[0].IsChecked);
            Assert.False(window.Find<ChangesCardView>()!.IsEffectivelyVisible);
            Assert.True(button.Flyout!.IsOpen);
            Assert.False(items[8].IsEnabled); // «закреплено» скрытой панели — тусклое
            popup.Click(items[0]); // вернули
            await Ui.Flush();
            Assert.True(dock.Panel("changes")!.IsVisible);

            popup.Click(items[9]); // открепили «Процесс» — вкладка внизу, панели в колонке нет
            await Ui.Flush();
            window.UpdateLayout();
            Assert.True(dock.Panel("process")!.IsTab);
            Assert.False(window.Find<ProcessCardView>()!.IsEffectivelyVisible);
            var tab = window.Find<Button>(candidate => candidate.Classes.Contains("tab") && candidate.DataContext is DockPanelViewModel { Key: "process" })!;
            Assert.True(tab.IsEffectivelyVisible);
            Assert.True(store.Current!.Panels!.Single(panel => panel.Key == "process").Pinned is false);
            tab.Flyout!.ShowAt(tab); // открываем поверх — как клик по вкладке (после закрытия меню клик глохнет в его светлом закрытии)
            await Ui.Flush();
            var tabPopover = (tab.Flyout as ContextFlyout)!.Presenter;
            Assert.NotNull(tabPopover);
            Assert.NotNull(TopLevel.GetTopLevel(tabPopover!)!.Find<ProcessCardView>());
            window.Snapshot("r06-dock-tab", TopLevel.GetTopLevel(tabPopover!)!);

            button.Flyout!.ShowAt(button);
            await Ui.Flush();
            popup.UpdateLayout();
            var again = menu.All<MenuItem>().ToList();
            popup.Click(again[9]); // закрепили обратно
            await Ui.Flush();
            window.UpdateLayout();
            Assert.False(tab.IsEffectivelyVisible);
            Assert.True(window.Find<ProcessCardView>()!.IsEffectivelyVisible);
        }, layoutStore: store);
    }

    /// <summary>Заголовок пункта: строка (переключатели, заголовок) или панель «название + подпись» («позже», команды).</summary>
    private static string TitleOf(object? header) => header switch
    {
        string text => text,
        StackPanel panel => panel.Children.OfType<TextBlock>().First().Text ?? string.Empty,
        _ => string.Empty,
    };

    [Fact]
    public async Task Context_popover_shows_percent_tokens_and_input_output()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            supervisor.Event("s_1", 2, "usage", """{"inputTokens":82400,"outputTokens":1200,"contextUsedTokens":82400,"contextWindowTokens":200000}""");
            await Ui.SettleAsync(app);
            window.UpdateLayout();
            Assert.NotNull(window.VisibleText("41%")); // метр в композере

            var meter = window.Find<Button>(button => ToolTip.GetTip(button) as string == "Контекст")!;
            var popover = window.OpenFlyout(meter);
            var popupWindow = TopLevel.GetTopLevel(popover)!;
            popupWindow.UpdateLayout();
            Assert.NotNull(popover.VisibleText("Контекст:"));
            Assert.NotNull(popover.VisibleText("41%"));
            Assert.NotNull(popover.VisibleText(session.Usage.ContextTokensText));
            Assert.NotNull(popover.VisibleText("Вход · Выход"));
            Assert.NotNull(popover.All<TextBlock>(text => text.Text is { } value && value.StartsWith("Сожмётся на 80") && text.IsEffectivelyVisible).FirstOrDefault());
            window.Snapshot("home-context-popover", popupWindow);
        });
    }
}
