using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Rharness.Desktop.Views.Home.Dock;

/// <summary>
/// Ключ иконки дескриптора панели (<c>Diff</c>, <c>Server</c>) → геометрия темы (<c>IconDiff</c>, <c>IconServer</c> в
/// Themes/Steklo.Icons.axaml). Presentation не знает про Avalonia — икона в дескрипторе строкой.
/// </summary>
public sealed class PanelIconConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string key && Application.Current?.TryFindResource("Icon" + key, out var icon) == true ? icon : null;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
