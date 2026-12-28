using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Rharness.Presentation;
using Rharness.Presentation.Remote;
using Rharness.Protocol;

namespace Rharness.Desktop.Views;

/// <summary>
/// Диалог Remote control (R0.10b). Esc — закрыть: ловим на уровне окна туннелем, потому что фокус в момент Esc может быть
/// где угодно или нигде — RharnessCommand гасит свою кнопку на время команды, и Avalonia сбрасывает фокус с отключённого
/// элемента (находка headless-теста). По открытию фокус — в диалог (сам UserControl Focusable): Esc и Tab отсюда.
/// «Копировать» — url (с токеном) в буфер обмена и «Скопировано» на 2 с
/// (<see cref="Rharness.Presentation.Remote.RemoteControlViewModel.MarkCopied"/>); буфер — Desktop, поэтому здесь.
/// </summary>
public partial class RemoteControlView : UserControl
{
    private AppViewModel? _app;

    public RemoteControlView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (e.Root is InputElement root)
        {
            root.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (e.Root is InputElement root)
        {
            root.RemoveHandler(KeyDownEvent, OnKeyDown);
        }

        base.OnDetachedFromVisualTree(e);
    }

    private void Attach()
    {
        if (_app is { } previous)
        {
            previous.PropertyChanged -= OnAppChanged;
        }

        _app = DataContext as AppViewModel;
        if (_app is { } app)
        {
            app.PropertyChanged += OnAppChanged;
        }
    }

    private void OnAppChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppViewModel.Shell) && _app?.Shell is { } shell)
        {
            shell.Remote.PropertyChanged -= OnRemoteChanged;
            shell.Remote.PropertyChanged += OnRemoteChanged;
        }
    }

    private void OnRemoteChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RemoteControlViewModel.IsOpen) && _app?.Shell?.Remote.IsOpen == true)
        {
            Focus(); // диалог открылся — Esc и Tab отсюда
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _app?.Shell?.Remote.IsOpen == true)
        {
            e.Handled = true;
            _app.Shell.Remote.Close();
        }
    }

    private async void OnCopy(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_app?.Shell?.Remote is not { Url: { Length: > 0 } url } remote || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        try
        {
            await clipboard.SetTextAsync(url);
            remote.MarkCopied();
        }
        catch (Exception)
        {
            // буфер обмена недоступен (headless, без окна) — не ошибка доступа
        }
    }
}

/// <summary>Адрес машины в подписи: «Wi-Fi · 192.168.1.10» / «Tailscale · 100.64.0.5».</summary>
public sealed class RemoteAddressTitle : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is RemoteAddress address
        ? (address.Kind == RemoteAddressKind.Tailscale ? "Tailscale" : "Wi-Fi") + " · " + address.Ip
        : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Адрес — тот, что сейчас в QR (многозначная привязка: адрес, выбранный адрес) — галочка у него.</summary>
public sealed class RemoteAddressSelected : IMultiValueConverter
{
    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
        values.Count == 2 && values[0] is RemoteAddress address && values[1] is RemoteAddress selected && address == selected;

    public object ConvertBack(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
