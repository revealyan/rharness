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

/// <summary>
/// Подпись чипа композера (кадр H: в ряду только значения — «Claude Code», «ak-pro», «Opus 4.6»): есть значение — подпись скрыта
/// (уходит в подсказку), нет значения — показываем подпись («Ветка», «Модель»). Порядок: Label, ValueText.
/// </summary>
public sealed class ChipLabel : IMultiValueConverter
{
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
        values.Count > 1 && values[1] is string { Length: > 0 } ? null : values.Count > 0 ? values[0] : null;

    public object? ConvertBack(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Число ≠ 0 → true (не показывать «+0» / «−0» у файлов без добавленных или без удалённых строк).</summary>
public sealed class IsNotZero : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is int number && number != 0;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
