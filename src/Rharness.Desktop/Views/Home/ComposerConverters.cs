using System.Globalization;
using Avalonia.Data.Converters;

namespace Rharness.Desktop.Views.Home;

/// <summary>Доля контекста (0..1, из Usage.ContextFraction) → проценты 0..100 для ProgressLine; null — неизвестно.</summary>
public sealed class ContextPercent : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is double fraction ? Math.Clamp(fraction * 100, 0.0, 100.0) : null;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Пустая строка → «—» (контекст-метр, пока харнес не прислал usage).</summary>
public sealed class OrDash : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string { Length: 0 } ? "—" : value;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
