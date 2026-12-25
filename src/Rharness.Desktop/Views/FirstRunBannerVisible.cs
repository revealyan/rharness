using System.Globalization;
using Avalonia.Data.Converters;

namespace Rharness.Desktop.Views;

/// <summary>
/// Видимость баннера первого запуска = IsOnHome &amp; IsConnected &amp; !IsConfigured &amp; !BannerDismissed — то же, что
/// <c>AppViewModel.ShowFirstRunBanner</c> (только на главной; настройки открываются поверх), но по свойствам, которые
/// view-model поднимает при изменении: при переходе в Connected поднимается только <c>IsConnected</c>, а сам
/// <c>ShowFirstRunBanner</c> — нет. Порядок значений: IsOnHome, IsConnected, IsConfigured, BannerDismissed.
/// </summary>
public sealed class FirstRunBannerVisible : IMultiValueConverter
{
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
        values is [true, true, false, false];

    public object? ConvertBack(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
