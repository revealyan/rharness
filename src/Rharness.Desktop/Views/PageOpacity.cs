using System.Globalization;
using Avalonia.Data.Converters;

namespace Rharness.Desktop.Views;

/// <summary>
/// true → 1.0, false → 0.0: так Opacity страницы привязан к IsOnHome / IsOnSettings, а переход между страницами —
/// fade через DoubleTransition на самой странице (кадр H: переключение Главная ⇄ Настройки).
/// </summary>
public sealed class PageOpacity : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is true ? 1.0 : 0.0;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
