using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Rharness.Desktop.Controls;
using Rharness.Protocol;

namespace Rharness.Desktop.Views.Settings;

/// <summary>Пункт навигации настроек → иконка набора v2 (Themes/Steklo.Icons.axaml): Аккаунты · Харнесы · Окружение · MCP · Навыки · Супервизор · О программе.</summary>
public sealed class TabIcon : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = (value as string) switch
        {
            "Общие" => "IconSet",
            "Аккаунты" => "IconUser",
            "Харнесы" => "IconTerm",
            "Окружение" => "IconEnv",
            "MCP" => "IconLink",
            "Навыки" => "IconSpark",
            "Супервизор" => "IconServer",
            "О программе" => "IconInfo",
            _ => null,
        };
        return key is not null && Application.Current?.TryGetResource(key, out var geometry) == true ? geometry : null;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Статус аккаунта → точка: рабочий — зелёная, протух — красная, не проверен — серая.</summary>
public sealed class AccountStatusToDot : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is AccountStatus status
        ? status switch
        {
            AccountStatus.Valid => StatusDotState.Ok,
            AccountStatus.Invalid => StatusDotState.Error,
            _ => StatusDotState.Neutral,
        }
        : StatusDotState.Neutral;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Состояние харнеса → точка: установлен — зелёная, устарел — оранжевая, не установлен — серая.</summary>
public sealed class HarnessStateToDot : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is HarnessState state
        ? state switch
        {
            HarnessState.Installed => StatusDotState.Ok,
            HarnessState.InstalledOutdated => StatusDotState.Warning,
            _ => StatusDotState.Neutral,
        }
        : StatusDotState.Neutral;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Bool → точка: true — зелёная (инструмент найден), false — серая.</summary>
public sealed class BoolToDot : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? StatusDotState.Ok : StatusDotState.Neutral;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Статус аккаунта → кисть текста состояния: рабочий — мягкий зелёный, протух — мягкий красный, иначе — приглушённый.</summary>
public sealed class AccountStatusBrush : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = value switch
        {
            AccountStatus.Valid => "StekloGreenSoftBrush",
            AccountStatus.Invalid => "StekloRedSoftBrush",
            _ => "StekloMutedBrush",
        };
        return Application.Current is { } app && app.TryFindResource(key, out var brush) ? brush : Brushes.Gray;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Bool → кисть текста: true — мягкий зелёный (найден), false — тусклый.</summary>
public sealed class BoolBrush : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = value is true ? "StekloGreenSoftBrush" : "StekloDimBrush";
        return Application.Current is { } app && app.TryFindResource(key, out var brush) ? brush : Brushes.Gray;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// Текст состояния харнеса из живых значений State · InstalledVersion · CatalogVersion (тот же текст, что
/// <c>HarnessItemViewModel.StateText</c>, но тот не пересчитывается после установки версии: Apply ставит State первым
/// и поднимает StateText с пустой версией, а InstalledVersion меняет молча). Порядок: State, InstalledVersion, CatalogVersion.
/// </summary>
public sealed class HarnessStateText : IMultiValueConverter
{
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        var state = values.Count > 0 && values[0] is HarnessState current ? current : HarnessState.NotInstalled;
        var installed = values.Count > 1 && values[1] is string version && version.Length > 0 ? version : null;
        var catalog = values.Count > 2 && values[2] is string latest && latest.Length > 0 ? latest : null;
        return state switch
        {
            HarnessState.Installed => "установлен · " + installed,
            HarnessState.InstalledOutdated => $"устарел · {installed} → {catalog}",
            _ => "не установлен",
        };
    }

    public object? ConvertBack(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Число 0 / null / пустая коллекция → true (показать «пусто»).</summary>
public sealed class IsEmpty : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        null => true,
        int count => count == 0,
        System.Collections.ICollection collection => collection.Count == 0,
        string text => text.Length == 0,
        _ => false,
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Число 0 / null / пустая коллекция → false (обратное <see cref="IsEmpty"/>): «есть записи».</summary>
public sealed class IsNotEmpty : IValueConverter
{
    private static readonly IsEmpty Empty = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => !(bool)Empty.Convert(value, targetType, parameter, culture)!;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
