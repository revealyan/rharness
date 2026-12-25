using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Rharness.Presentation;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Строка шага группы (кадр H: «› Поиск …», «› Правка …», «› Команда …», «› Файлы …»): подпись по тому, что шаг уже знает.
/// Порядок значений: Name, Command, FileEdit. Правка и команда — факты события (точнее имени инструмента).
/// </summary>
public sealed class ToolStepKind : IMultiValueConverter
{
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        var name = values.Count > 0 && values[0] is string tool ? tool : string.Empty;
        var hasCommand = values.Count > 1 && values[1] is string;
        var hasEdit = values.Count > 2 && values[2] is FileChangeViewModel;
        if (hasEdit)
        {
            return "Правка";
        }

        if (hasCommand)
        {
            return "Команда";
        }

        return name.ToLowerInvariant() switch
        {
            "grep" or "websearch" or "webfetch" or "search" => "Поиск",
            "read" or "notebookread" => "Чтение",
            "ls" or "listdir" or "glob" or "find" => "Файлы",
            "bash" or "shell" or "powershell" => "Команда",
            "edit" or "write" or "multiedit" or "notebookedit" => "Правка",
            _ => name,
        };
    }

    public object? ConvertBack(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Число шагов → «12 шагов» (кадр H: шапка группы «⌄ 12 шагов»).</summary>
public sealed class StepCountText : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int count ? Formatting.Count(count, "шаг", "шага", "шагов") : string.Empty;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Метa группы шагов (кадр H: «3 мин · 2 файла»): длительность и, если правились, число файлов. Порядок: TotalDurationMs, FileCount.</summary>
public sealed class GroupMetaText : IMultiValueConverter
{
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        var duration = values.Count > 0 && values[0] is int ms ? Formatting.Duration(ms) : null;
        var files = values.Count > 1 && values[1] is int count && count > 0 ? Formatting.Count(count, "файл", "файла", "файлов") : null;
        return string.Join(" · ", new[] { duration, files }.Where(part => part is not null));
    }

    public object? ConvertBack(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Строка состояния шага: ошибка — мягкий красный, иначе — тусклый (время и «готово»).</summary>
public sealed class StepStatusBrush : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? ThemeBrush.Get("StekloRedSoftBrush") : ThemeBrush.Get("StekloDimBrush");

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Строка диффа (кадр H): добавленная — #7be394, удалённая — #ffa8a2, контекст — текст «Стекла».</summary>
public sealed class DiffLineBrush : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is DiffLineKind kind
        ? kind switch
        {
            DiffLineKind.Added => ThemeBrush.Get("StekloGreenSoftBrush"),
            DiffLineKind.Removed => ThemeBrush.Get("StekloRedSoftBrush"),
            _ => ThemeBrush.Get("StekloTextBrush"),
        }
        : ThemeBrush.Get("StekloTextBrush");

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Фон строки диффа (v2 diff/add-bg · diff/del-bg): добавленная — зелёное 14 %, удалённая — красное 15 %, контекст — прозрачный.</summary>
public sealed class DiffLineBackground : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is DiffLineKind kind
        ? kind switch
        {
            DiffLineKind.Added => ThemeBrush.Get("StekloDiffAddBgBrush"),
            DiffLineKind.Removed => ThemeBrush.Get("StekloDiffDelBgBrush"),
            _ => Brushes.Transparent,
        }
        : Brushes.Transparent;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
