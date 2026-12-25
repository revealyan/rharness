using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Rharness.Protocol;

namespace Rharness.Desktop.Views.Home;

/// <summary>Число строк с знаком из параметра: <c>ConverterParameter=+</c> → «+3», <c>ConverterParameter=−</c> → «−1» (для раздельной зелёной/красной окраски).</summary>
public sealed class LineCountText : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int count ? (parameter as string ?? "+") + count.ToString(CultureInfo.InvariantCulture) : string.Empty;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Подзаголовок карточки «Изменения» (кадр H: «за ход · 3 файла»): 0 файлов — просто «за ход».</summary>
public sealed class FileCountText : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int count && count > 0 ? "за ход · " + Rharness.Presentation.Formatting.Count(count, "файл", "файла", "файлов") : "за ход";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Заголовок карточки апрува по инструменту: «Разрешить команду?» для оболочек, «Разрешить правку?» для редакторов, иначе «Разрешить {инструмент}?». Знак предупреждения — иконка в ApprovalView.</summary>
public sealed class ApprovalTitle : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var tool = value as string ?? string.Empty;
        return tool.ToLowerInvariant() switch
        {
            "bash" or "shell" or "powershell" or "execute" => "Разрешить команду?",
            "edit" or "write" or "multiedit" or "notebookedit" => "Разрешить правку?",
            _ => $"Разрешить {tool}?",
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Текст решения карточки апрува: разрешено (в любом виде) — мягкий зелёный, отклонено — мягкий красный, закрыто без решения — тусклый.</summary>
public sealed class ApprovalDecisionBrush : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        ApprovalDecision.Allow or ApprovalDecision.AllowForSession or ApprovalDecision.AllowAlways => ThemeBrush.Get("StekloGreenSoftBrush"),
        ApprovalDecision.Deny => ThemeBrush.Get("StekloRedSoftBrush"),
        _ => ThemeBrush.Get("StekloDimBrush"),
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
