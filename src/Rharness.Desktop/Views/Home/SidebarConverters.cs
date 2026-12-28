using System.Globalization;
using Avalonia;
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

/// <summary>Харнес строки сайдбара → иконка (R0.11b, features 2.10): claude — IconSpark (как у «rharness»), codex — IconCodex,
/// другой — IconHarness (две рамки). Геометрии — из Themes/Steklo.Icons.axaml.</summary>
public sealed class HarnessIcon : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = (value as string)?.ToLowerInvariant() switch
        {
            "claude" => "IconSpark",
            "codex" => "IconCodex",
            _ => "IconHarness",
        };
        return Application.Current?.TryGetResource(key, out var geometry) == true ? geometry : null;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Харнес строки → подпись для подсказки у иконки: «Claude Code», «Codex».</summary>
public sealed class HarnessTitle : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string harness ? Rharness.Presentation.Session.HarnessNames.Title(harness) : null;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
