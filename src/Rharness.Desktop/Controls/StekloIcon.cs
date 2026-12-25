using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace Rharness.Desktop.Controls;

/// <summary>
/// Иконка «Стекла» (Perimeter v2 «Иконки · 16 px, stroke 1.5»): контурная геометрия <see cref="Data"/> (Themes/Steklo.Icons.axaml,
/// ключи <c>Icon*</c>), штрих 1.5 с круглыми концами, без заливки; цвет — <see cref="TemplatedControl.Foreground"/> (наследуется от
/// кнопки и её состояний hover/disabled). Размер — <see cref="Size"/> (по умолчанию 16). Шаблон — Themes/Steklo.Controls.axaml.
/// </summary>
public class StekloIcon : TemplatedControl
{
    public static readonly StyledProperty<Geometry?> DataProperty =
        AvaloniaProperty.Register<StekloIcon, Geometry?>(nameof(Data));

    public static readonly StyledProperty<double> SizeProperty =
        AvaloniaProperty.Register<StekloIcon, double>(nameof(Size), 16);

    /// <summary>Геометрия 16×16 из Themes/Steklo.Icons.axaml; null — пустое место (не рисует).</summary>
    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <summary>Сторона квадрата иконки; геометрия прочерчена в координатах 0–16 и масштабируется под размер.</summary>
    public double Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    public StekloIcon()
    {
        Focusable = false;
        Width = Height = Size;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SizeProperty)
        {
            Width = Height = change.GetNewValue<double>();
        }
    }
}
