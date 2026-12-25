using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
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

/// <summary>Текст шага без повтора имени инструмента: Summary = «Bash: dotnet test» / «Read C:\x» → «dotnet test» / «C:\x». Порядок: Summary, Name.</summary>
public sealed class ToolStepText : IMultiValueConverter
{
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        var summary = values.Count > 0 && values[0] is string text ? text : string.Empty;
        var name = values.Count > 1 && values[1] is string tool ? tool : string.Empty;
        if (name.Length > 0 && summary.StartsWith(name, StringComparison.Ordinal))
        {
            var rest = summary[name.Length..].TrimStart(':', ' ');
            if (rest.Length > 0)
            {
                return rest;
            }
        }

        return summary;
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

/// <summary>Строка диффа: добавленная — мягкий зелёный, удалённая — мягкий красный, заголовок хунка — акцент, шапка — тусклая, контекст — текст.</summary>
public sealed class DiffLineBrush : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is DiffLineKind kind
        ? kind switch
        {
            DiffLineKind.Added => ThemeBrush.Get("StekloGreenSoftBrush"),
            DiffLineKind.Removed => ThemeBrush.Get("StekloRedSoftBrush"),
            DiffLineKind.Hunk => ThemeBrush.Get("StekloAccentLightBrush"),
            DiffLineKind.Header => ThemeBrush.Get("StekloDimBrush"),
            _ => ThemeBrush.Get("StekloTextBrush"),
        }
        : ThemeBrush.Get("StekloTextBrush");

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
