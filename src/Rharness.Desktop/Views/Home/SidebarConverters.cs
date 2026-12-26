using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Rharness.Desktop.Controls;

namespace Rharness.Desktop.Views.Home;

/// <summary>Состояние соединения машины → точка таба «Машины»: подключена — зелёная, иначе — серая.</summary>
public sealed class MachineConnectedToDot : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is true ? StatusDotState.Ok : StatusDotState.Neutral;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Есть архив → «Архив (N)» показан; нет — скрыт.</summary>
public sealed class HasArchive : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is int count && count > 0;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Отступ дочерней строки (0/16) → ширина проставки слева.</summary>
public sealed class IndentToWidth : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is double indent ? indent : 0d;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
