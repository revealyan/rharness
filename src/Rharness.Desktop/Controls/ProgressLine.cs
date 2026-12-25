using Avalonia;
using Avalonia.Controls.Primitives;

namespace Rharness.Desktop.Controls;

/// <summary>
/// Тонкая полоса прогресса (кадр C: «загрузка · 80 %»): <see cref="Percent"/> 0–100 (<c>null</c> + <see cref="IsIndeterminate"/>
/// — размер неизвестен, полоса бежит), справа — подпись <see cref="Text"/> («загрузка · 45%», «распаковка»).
/// Рисуется <see cref="ProgressBar"/> из темы: акцент на линии палитры, 4 px.
/// </summary>
public class ProgressLine : TemplatedControl
{
    public static readonly StyledProperty<double?> PercentProperty =
        AvaloniaProperty.Register<ProgressLine, double?>(nameof(Percent));

    public static readonly StyledProperty<bool> IsIndeterminateProperty =
        AvaloniaProperty.Register<ProgressLine, bool>(nameof(IsIndeterminate));

    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<ProgressLine, string?>(nameof(Text));

    public ProgressLine()
    {
        Focusable = false;
    }

    /// <summary>Проценты 0–100; null — неизвестно (тогда полоса — бегущая).</summary>
    public double? Percent
    {
        get => GetValue(PercentProperty);
        set => SetValue(PercentProperty, value);
    }

    /// <summary>Размер неизвестен — полоса бежит, не показывая долю.</summary>
    public bool IsIndeterminate
    {
        get => GetValue(IsIndeterminateProperty);
        set => SetValue(IsIndeterminateProperty, value);
    }

    /// <summary>Подпись справа; пустая — не показывается.</summary>
    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }
}
