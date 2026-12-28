using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;

namespace Rharness.Desktop.Controls;

/// <summary>Вариант <see cref="ChoiceChip"/>: значение (уходит в спеку запуска), подпись в списке; серый (<see cref="IsEnabled"/> false)
/// показан притушенным с подписью <see cref="Note"/> («не установлен → Установить», R0.11b) и по клику не выбирается, а просит
/// действия — <see cref="ChoiceChip.OptionActivated"/>.</summary>
public sealed record ChipOption(string Value, string Label, bool IsEnabled = true, string? Note = null);

/// <summary>
/// Чип со списком вариантов (кадр H: «Модель ›», «Права ›», «Проект ›»): клик открывает <see cref="MenuFlyout"/>
/// с пунктами <see cref="Options"/>; выбранный пункт — в <see cref="Chip.DisplayText"/>, значение — в
/// <see cref="SelectedValue"/>, событие — <see cref="Selected"/>. Выглядит как <see cref="Chip"/> со стрелкой.
/// </summary>
public class ChoiceChip : Chip
{
    public static readonly StyledProperty<IReadOnlyList<ChipOption>> OptionsProperty =
        AvaloniaProperty.Register<ChoiceChip, IReadOnlyList<ChipOption>>(nameof(Options), Array.Empty<ChipOption>());

    public static readonly StyledProperty<string?> SelectedValueProperty =
        AvaloniaProperty.Register<ChoiceChip, string?>(nameof(SelectedValue));

    private MenuFlyout? _flyout;
    private bool _pressed;

    public ChoiceChip()
    {
        ShowChevron = true;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    /// <summary>Тема общая с <see cref="Chip"/>.</summary>
    protected override Type StyleKeyOverride => typeof(Chip);

    public IReadOnlyList<ChipOption> Options
    {
        get => GetValue(OptionsProperty);
        set => SetValue(OptionsProperty, value);
    }

    /// <summary>Значение выбранного варианта; null — ничего не выбрано.</summary>
    public string? SelectedValue
    {
        get => GetValue(SelectedValueProperty);
        set => SetValue(SelectedValueProperty, value);
    }

    /// <summary>Человек выбрал вариант в списке.</summary>
    public event EventHandler<ChipOption>? Selected;

    /// <summary>Нажали серый вариант (не установлен): выбрать нельзя — просим действия (установку).</summary>
    public event EventHandler<ChipOption>? OptionActivated;

    /// <summary>Список открыт (диагностика, тесты).</summary>
    public bool IsDropDownOpen => _flyout?.IsOpen == true;

    /// <summary>Пункты последнего открытого списка в порядке <see cref="Options"/> (диагностика, тесты).</summary>
    public IReadOnlyList<MenuItem> MenuItems { get; private set; } = Array.Empty<MenuItem>();

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (IsEnabled && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _pressed = true;
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_pressed && IsEnabled && e.GetCurrentPoint(this).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonReleased)
        {
            _pressed = false;
            Open();
            e.Handled = true;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SelectedValueProperty)
        {
            var selected = Options.FirstOrDefault(option => option.Value == change.GetNewValue<string?>());
            DisplayText = selected?.Label ?? change.GetNewValue<string?>();
        }
    }

    private void Open()
    {
        _flyout?.Hide();
        var flyout = new MenuFlyout { Placement = PlacementMode.Bottom };
        foreach (var option in Options)
        {
            var current = option.Value == SelectedValue;
            if (!option.IsEnabled)
            {
                // серый: заголовок притушен, под ним подпись акцентом («не установлен → Установить»); клик — не выбор, а просьба действия
                flyout.Items.Add(GreyItem(option, flyout));
                continue;
            }

            // выбранный пункт — галочка-иконка набора v2 (IconCheck из Themes/Steklo.Icons.axaml)
            var item = new MenuItem
            {
                Header = option.Label,
                Icon = current && Application.Current?.TryGetResource("IconCheck", out var check) == true && check is Geometry geometry
                    ? new StekloIcon { Data = geometry, Size = 14 }
                    : null,
            };
            item.Click += (_, _) =>
            {
                SelectedValue = option.Value;
                Selected?.Invoke(this, option);
                flyout.Hide();
            };
            flyout.Items.Add(item);
        }

        _flyout = flyout;
        MenuItems = flyout.Items.OfType<MenuItem>().ToArray();
        flyout.ShowAt(this);
    }

    private MenuItem GreyItem(ChipOption option, MenuFlyout flyout)
    {
        var note = new TextBlock
        {
            Text = option.Note ?? string.Empty,
            Classes = { "caption", "accent" },
            IsVisible = option.Note is not null,
        };
        var item = new MenuItem
        {
            Header = new StackPanel { Spacing = 2, Children = { new TextBlock { Text = option.Label, Classes = { "dim" } }, note } },
        };
        item.Click += (_, _) =>
        {
            OptionActivated?.Invoke(this, option);
            flyout.Hide();
        };
        return item;
    }
}
