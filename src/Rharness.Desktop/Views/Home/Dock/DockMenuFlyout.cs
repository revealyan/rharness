using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Rharness.Presentation;

namespace Rharness.Desktop.Views.Home.Dock;

/// <summary>
/// Меню «+» колонки и «⋯» в шапке чата (R0.6b): настоящие <c>MenuItem</c>/<c>Separator</c> собираются из списка
/// <see cref="MenuItemViewModel"/> (вид пункта — <see cref="MenuEntryKind"/>): переключатели — TwoWay-биндинг галочки
/// к view-model, действие — команда (недоступна, пока команда не может), заголовок и «позже» — тусклые. Presenter
/// держит (PopupRoot — отдельный TopLevel) — headless-тесты кликают пункты в окне попапа.
/// </summary>
public sealed class DockMenuFlyout : MenuFlyout
{
    public MenuFlyoutPresenter? Presenter { get; private set; }

    protected override Control CreatePresenter()
    {
        var presenter = Presenter = (MenuFlyoutPresenter)base.CreatePresenter();
        Rebuild();
        return presenter;
    }

    public static readonly StyledProperty<IReadOnlyList<MenuItemViewModel>?> MenuSourceProperty =
        AvaloniaProperty.Register<DockMenuFlyout, IReadOnlyList<MenuItemViewModel>?>(nameof(MenuSource));

    /// <summary>Пункты меню в порядке списка; меняется — меню пересобирается при открытии.</summary>
    public IReadOnlyList<MenuItemViewModel>? MenuSource
    {
        get => GetValue(MenuSourceProperty);
        set => SetValue(MenuSourceProperty, value);
    }

    public DockMenuFlyout()
    {
        Opened += (_, _) => Rebuild();
        // биндинг MenuSource может прийти позже presenter'а (DataContext наследуется через кнопку) — пересобираем и тогда
        MenuSourceProperty.Changed.AddClassHandler<DockMenuFlyout>((_, _) => Rebuild());
    }

    private void Rebuild()
    {
        if (Presenter is not { } presenter)
        {
            return; // ещё не открыт — соберём в CreatePresenter
        }

        var items = new List<Control>();
        foreach (var entry in MenuSource ?? [])
        {
            items.Add(entry.Kind switch
            {
                MenuEntryKind.Separator => new Separator(),
                MenuEntryKind.Heading => new MenuItem { Header = entry.Title, IsEnabled = false, FontWeight = FontWeight.Medium, Foreground = Steklo("StekloMutedBrush") },
                MenuEntryKind.Later => new MenuItem { Header = HeaderOf(entry), IsEnabled = false },
                MenuEntryKind.Toggle => Toggle(entry),
                _ => Action(entry),
            });
        }

        presenter.ItemsSource = items; // элементы — сами контролы (MenuItem/Separator), обёрток нет
    }

    private static MenuItem Toggle(MenuItemViewModel entry)
    {
        var item = new MenuItem { Header = entry.Title, ToggleType = MenuItemToggleType.CheckBox, StaysOpenOnClick = true };
        item[!MenuItem.IsCheckedProperty] = new Binding(nameof(MenuItemViewModel.IsChecked)) { Source = entry, Mode = BindingMode.TwoWay };
        item[!MenuItem.IsEnabledProperty] = new Binding(nameof(MenuItemViewModel.IsEnabled)) { Source = entry };
        return item;
    }

    private static MenuItem Action(MenuItemViewModel entry) => new()
    {
        Header = entry.Hint is null ? entry.Title : HeaderOf(entry), // без подписи — просто строка (тесты читают Header)
        Command = entry.Command,
    };

    /// <summary>Заголовок пункта: название и подпись тусклым («позже», аргумент команды) через 16 — R0.12b: было Spacing 16 + Margin 16 = 32.</summary>
    private static StackPanel HeaderOf(MenuItemViewModel entry) => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 16,
        Children =
        {
            new TextBlock { Text = entry.Title, VerticalAlignment = VerticalAlignment.Center },
            new TextBlock
            {
                Text = entry.Hint, Classes = { "meta", "dim" },
                IsVisible = !string.IsNullOrEmpty(entry.Hint), VerticalAlignment = VerticalAlignment.Center,
            },
        },
    };

    private static IBrush? Steklo(string key) =>
        Application.Current?.TryFindResource(key, out var value) == true ? value as IBrush : null;
}
