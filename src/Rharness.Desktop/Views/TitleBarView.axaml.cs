using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Rharness.Desktop.Views;

/// <summary>
/// Рамка окна: перетаскивание за полосу, двойной клик — развернуть/восстановить, кнопки свернуть · развернуть · закрыть.
/// Кнопки — обычные клики (не мешают перетаскиванию: обработчик полосы смотрит исходный элемент).
/// </summary>
public partial class TitleBarView : UserControl
{
    public TitleBarView()
    {
        InitializeComponent();
        Root.PointerPressed += OnPointerPressed;
        Root.DoubleTapped += OnDoubleTapped;
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Control { } source && source.FindAncestorOfType<Button>() is not null)
        {
            return; // кнопки рамки — не перетаскивание
        }

        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && VisualRoot is Window { WindowState: not WindowState.FullScreen } window)
        {
            window.BeginMoveDrag(e);
        }
    }

    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Control { } source && source.FindAncestorOfType<Button>() is not null)
        {
            return;
        }

        ToggleMaximize();
    }

    private void OnMinimize(object? sender, RoutedEventArgs e)
    {
        if (VisualRoot is Window window)
        {
            window.WindowState = WindowState.Minimized;
        }
    }

    private void OnMaximize(object? sender, RoutedEventArgs e) => ToggleMaximize();

    private void OnClose(object? sender, RoutedEventArgs e)
    {
        if (VisualRoot is Window window)
        {
            window.Close();
        }
    }

    private void ToggleMaximize()
    {
        if (VisualRoot is Window window)
        {
            window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
    }
}
