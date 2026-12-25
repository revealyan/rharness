using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;

namespace Rharness.Desktop.Controls;

/// <summary>Вариант <see cref="ChoiceChip"/>: значение (уходит в спеку запуска) и подпись в списке.</summary>
public sealed record ChipOption(string Value, string Label);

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

    /// <summary>Список открыт (диагностика, тесты).</summary>
    public bool IsDropDownOpen => _flyout?.IsOpen == true;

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
        flyout.ShowAt(this);
    }
}
