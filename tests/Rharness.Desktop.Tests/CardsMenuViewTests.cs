using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Tests;

/// <summary>Колонка карточек (кадр H): меню «+ Карточка» с галочками переключает видимость, «позже» — тусклые; поповер контекста.</summary>
public sealed class CardsMenuViewTests : HeadlessTest
{
    [Fact]
    public async Task Add_card_menu_lists_cards_with_checkmarks_and_toggles_visibility()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            window.UpdateLayout();
            var button = window.Find<Button>(candidate => candidate.Flyout is CardsMenuFlyout { ItemsSource: not null } && candidate.IsEffectivelyVisible)!; // «+ Карточка» (меню с ItemsSource; строки сайдбара тоже используют CardsMenuFlyout)
            var menu = window.OpenFlyout(button);
            var popupWindow = TopLevel.GetTopLevel(menu)!;
            popupWindow.UpdateLayout();
            var items = menu.All<MenuItem>().ToList();
            Assert.Equal(6, items.Count);
            Assert.Equal(["Изменения", "Процесс", "Файлы", "Терминал", "Браузер", "Приложение"],
                items.Select(item => ((CardMenuItemViewModel)item.DataContext!).Title).ToArray());
            Assert.True(items[0].IsChecked); // обе карточки видны
            Assert.True(items[1].IsChecked);
            Assert.False(items[2].IsEnabled); // «Файлы» — позже: тусклый, некликабельный
            Assert.False(items[5].IsEnabled);
            Assert.Equal(4, menu.All<TextBlock>(text => text.Text == "позже" && text.IsEffectivelyVisible).Count);
            window.Snapshot("home-cards-menu", popupWindow);

            // клик по пункту — реальной мышью в окне попапа
            popupWindow.Click(items[0]);
            await Ui.Flush();
            window.UpdateLayout();
            Assert.False(session.Cards.Changes.IsVisible);
            Assert.False(items[0].IsChecked);
            Assert.False(window.Find<ChangesCardView>()!.IsEffectivelyVisible); // карточка ушла из колонки
            Assert.True(window.Find<ProcessCardView>()!.IsEffectivelyVisible);
            Assert.True(button.Flyout!.IsOpen); // меню не закрылось после клика — можно переключить несколько

            session.Cards.Changes.IsVisible = true; // вернули программно — галочка встала
            await Ui.Flush();
            Assert.True(items[0].IsChecked);
            popupWindow.Click(items[0]);
            await Ui.Flush();
            Assert.False(session.Cards.Changes.IsVisible);
            window.Snapshot("home-cards-hidden", popupWindow);
        });
    }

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
            Assert.Equal($"{Formatting.Tokens(82400)} / {Formatting.Tokens(200000)} токенов", session.Usage.ContextTokensText);
            Assert.NotNull(popover.VisibleText(session.Usage.ContextTokensText));
            Assert.NotNull(popover.VisibleText("Вход · Выход"));
            Assert.NotNull(popover.VisibleText(Formatting.Tokens(82400)));
            Assert.NotNull(popover.VisibleText(Formatting.Tokens(1200)));
            Assert.NotNull(popover.All<TextBlock>(text => text.Text is { } value && value.StartsWith("Сожмётся на 80") && text.IsEffectivelyVisible).FirstOrDefault());
            window.Snapshot("home-context-popover", popupWindow);
        });
    }
}
