using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Rharness.Desktop.Controls;
using Rharness.Protocol;

namespace Rharness.Desktop.Views.Home;

/// <summary>Кисть из темы «Стекло» по ключу ресурса (для конвертеров, возвращающих кисть).</summary>
internal static class ThemeBrush
{
    public static IBrush Get(string key) =>
        Application.Current is { } app && app.TryFindResource(key, out var brush) && brush is IBrush found ? found : Brushes.Gray;
}

/// <summary>Состояние сессии → точка сайдбара и шапки чата (как в кадре H): работает — зелёная, ждёт — оранжевая, упала — красная, готово — серая.</summary>
public sealed class SessionStateToDot : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is SessionState state
        ? state switch
        {
            SessionState.Running => StatusDotState.Ok,
            SessionState.Waiting => StatusDotState.Warning,
            SessionState.Exited => StatusDotState.Error,
            _ => StatusDotState.Neutral,
        }
        : StatusDotState.Neutral;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Карточка «Процесс»: true — зелёная (жив), false — красная (умер), null — серая (черновик, события ещё не было).</summary>
public sealed class ProcessRunningToDot : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        true => StatusDotState.Ok,
        false => StatusDotState.Error,
        _ => StatusDotState.Neutral,
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// Текст карточки «Процесс» по живым значениям (тот же формат, что <c>ProcessCardViewModel.StatusText</c>, но тот
/// пересчитывается только при смене IsRunning — Pid/ExitCode/Reason меняются молча, и привязка к StatusText застревает
/// на «Работает» без PID). Порядок: IsRunning, Pid, ExitCode, Reason.
/// </summary>
public sealed class ProcessStatusText : IMultiValueConverter
{
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        var running = values.Count > 0 && values[0] is bool isRunning ? isRunning : (bool?)null;
        var reason = values.Count > 3 && values[3] is string text && text.Length > 0 ? text : null;
        return running switch
        {
            true => values.Count > 1 && values[1] is int pid ? $"Работает · PID {pid}" : "Работает",
            false => "Умер · код " + (values.Count > 2 && values[2] is int code ? code.ToString(CultureInfo.InvariantCulture) : "?")
                     + (reason is { } why ? $" — {why}" : string.Empty),
            _ => "—",
        };
    }

    public object? ConvertBack(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Строка сайдбара активна: SessionId строки совпадает с SessionId активной сессии. Порядок: SessionId, активный SessionId.</summary>
public sealed class SessionIsActive : IMultiValueConverter
{
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
        values.Count > 1 && values[0] is string id && values[1] is string active && string.Equals(id, active, StringComparison.Ordinal);

    public object? ConvertBack(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Заливка строки сайдбара: активная — акцент на 45 % (StekloAccentFadeBrush), иначе прозрачная. Порядок значений тот же.</summary>
public sealed class SessionRowBackground : IMultiValueConverter
{
    private readonly SessionIsActive _active = new();

    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
        _active.Convert(values, targetType, parameter, culture) is true ? ThemeBrush.Get("StekloAccentFadeBrush") : Brushes.Transparent;

    public object? ConvertBack(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Два значения — одна ссылка (файл в карточке «Изменения» открыт). Порядок: файл, выбранный файл.</summary>
public sealed class IsSame : IMultiValueConverter
{
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
        values.Count > 1 && values[0] is not null && ReferenceEquals(values[0], values[1]);

    public object? ConvertBack(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Заливка строки файла в карточке «Изменения»: открытая — акцент на 45 %, иначе прозрачная. Порядок: файл, выбранный файл.</summary>
public sealed class FileRowBackground : IMultiValueConverter
{
    private readonly IsSame _same = new();

    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
        _same.Convert(values, targetType, parameter, culture) is true ? ThemeBrush.Get("StekloAccentFadeBrush") : Brushes.Transparent;

    public object? ConvertBack(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Имя сессии в шапке чата: пока нет (черновик) — «Новая сессия».</summary>
public sealed class SessionTitle : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string { Length: > 0 } title ? title : "Новая сессия";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Путь к папке проекта → имя (последняя папка); пусто — пусто (чип показывает подпись). То же правило, что ProjectGroupViewModel.Name.</summary>
public sealed class ProjectName : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path || path.Trim().Length == 0)
        {
            return string.Empty;
        }

        var trimmed = path.TrimEnd('\\', '/');
        var index = trimmed.LastIndexOfAny(['\\', '/']);
        return index < 0 ? trimmed : trimmed[(index + 1)..];
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
