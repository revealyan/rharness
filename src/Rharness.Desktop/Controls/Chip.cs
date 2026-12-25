using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Rharness.Desktop.Controls;

/// <summary>
/// Чип-пилюля (кадр H: ряд чипов в композере — харнес · аккаунт · модель…; инлайн-чипы в транскрипте):
/// тусклая подпись <see cref="Label"/> (11) и значение <see cref="DisplayText"/>. Псевдоклассы: <c>:selected</c> —
/// рамка акцентом (<see cref="IsSelected"/>), <c>:disabled</c> — 50 % прозрачности (<see cref="IsEnabled"/> = false).
/// Вариант со списком — <see cref="ChoiceChip"/>. Шаблон — Themes/Steklo.Controls.axaml.
/// </summary>
public class Chip : TemplatedControl
{
    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<Chip, string?>(nameof(Label));

    public static readonly StyledProperty<string?> DisplayTextProperty =
        AvaloniaProperty.Register<Chip, string?>(nameof(DisplayText));

    public static readonly StyledProperty<bool> IsSelectedProperty =
        AvaloniaProperty.Register<Chip, bool>(nameof(IsSelected));

    /// <summary>Стрелка «▾» справа — у чипа со списком (ChoiceChip включает).</summary>
    public static readonly StyledProperty<bool> ShowChevronProperty =
        AvaloniaProperty.Register<Chip, bool>(nameof(ShowChevron));

    /// <summary>Подпись слева («Харнес»); пустая — не показывается.</summary>
    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <summary>Значение («Claude Code»).</summary>
    public string? DisplayText
    {
        get => GetValue(DisplayTextProperty);
        set => SetValue(DisplayTextProperty, value);
    }

    /// <summary>Выбран в ряду — рамка акцентом, текст светлее.</summary>
    public bool IsSelected
    {
        get => GetValue(IsSelectedProperty);
        set => SetValue(IsSelectedProperty, value);
    }

    public bool ShowChevron
    {
        get => GetValue(ShowChevronProperty);
        set => SetValue(ShowChevronProperty, value);
    }

    public Chip()
    {
        Focusable = false;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsSelectedProperty)
        {
            PseudoClasses.Set(":selected", change.GetNewValue<bool>());
        }
    }
}
