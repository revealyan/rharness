using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Rharness.Desktop.Views.Home;

/// <summary>Панель «Процессы и порты»: колонки дерева, порты; TCP-порт — ссылка в браузер по умолчанию.</summary>
public partial class ProcessesPanelView : UserControl
{
    public ProcessesPanelView() => InitializeComponent();

    /// <summary>Ссылка порта: <c>http://localhost:port/</c> — системный браузер (харнес сам поднял dev-сервер — открыть его).</summary>
    private async void OnOpenPort(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string url } || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || TopLevel.GetTopLevel(this) is not { Launcher: { } launcher })
        {
            return;
        }

        try
        {
            await launcher.LaunchUriAsync(uri);
        }
        catch (Exception)
        {
            // браузер по умолчанию не открылся — тихо; адрес есть в подсказке
        }
    }
}

/// <summary>Уровень дерева → отступ строки: 16 px за уровень.</summary>
public sealed class DepthToIndent : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int depth ? new Thickness(16 * depth, 0, 0, 0) : default;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Время снимка для шапки панели: «14:05»; null — пусто.</summary>
public sealed class SnapshotTimeText : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is DateTime at ? Rharness.Presentation.Formatting.Time(at) : string.Empty;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
