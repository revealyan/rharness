using Rharness.Presentation;
using System.Globalization;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Views.Home;

/// <summary>Картинка панели «Файлы»: base64 (<c>files/image</c>) → <see cref="Bitmap"/>; null/не картинка — null.</summary>
public sealed class Base64ToBitmap : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string { Length: > 0 } base64)
        {
            return null;
        }

        try
        {
            using var stream = new MemoryStream(System.Convert.FromBase64String(base64));
            return new Bitmap(stream);
        }
        catch (Exception)
        {
            return null; // битые байты — вид покажет «не удалось»
        }
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Вид просмотра равен одному из перечисленных через запятую имён («Text», «Markdown», «Image», «Pdf,Media») — видимость части области просмотра.</summary>
public sealed class PreviewKindIs : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is FilePreviewKind kind && parameter is string names && names.Split(',').Select(name => name.Trim()).Any(name => Enum.TryParse<FilePreviewKind>(name, ignoreCase: true, out var expected) && kind == expected);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Узел дерева → иконка темы: каталог — IconFolder, картинка — IconImage, прочий файл — IconFile.</summary>
public sealed class NodeIcon : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not FileNodeViewModel node)
        {
            return null;
        }

        var key = node.IsDirectory ? "IconFolder" : FileKinds.KindOf(node.Path) == FilePreviewKind.Image ? "IconImage" : "IconFile";
        return Application.Current?.TryFindResource(key, out var icon) == true ? icon as Geometry : null;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Буква изменения в панели «Git» (U/M/A/D/R): новое — зелёный, удалённое/конфликт — красный, изменённое — янтарный, прочее — тусклый.</summary>
public sealed class ToneBrush : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is GitChangeTone tone
        ? ThemeBrush.Get(tone switch
        {
            GitChangeTone.Added => "StekloGreenSoftBrush",
            GitChangeTone.Deleted => "StekloRedSoftBrush",
            GitChangeTone.Modified => "StekloOrangeBrush",
            _ => "StekloDimBrush",
        })
        : ThemeBrush.Get("StekloDimBrush");

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Размер файла → «1,5 КБ»; 0/null — пусто.</summary>
public sealed class SizeText : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is long bytes && bytes > 0 ? Formatting.Bytes(bytes) : string.Empty;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Запись под .gitignore (node_modules и т.п.) — тусклым, обычная — текстом «Стекла».</summary>
public sealed class IgnoredBrush : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        ThemeBrush.Get(value is true ? "StekloDimBrush" : "StekloTextBrush");

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>true (ошибка) — мягкий красный, иначе — текст «Стекла».</summary>
public sealed class ErrorBrush : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        ThemeBrush.Get(value is true ? "StekloRedSoftBrush" : "StekloTextBrush");

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
