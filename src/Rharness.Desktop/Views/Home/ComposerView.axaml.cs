using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Views.Home;

public partial class ComposerView : UserControl
{
    public ComposerView()
    {
        InitializeComponent();
        // Туннельная фаза: класс-обработчик TextBox вставляет перевод строки по Enter раньше экземплярных обработчиков
        Input.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    /// <summary>Enter — отправить (Shift+Enter — новая строка); поле многострочное, поэтому перехватываем клавишу здесь (feature 5.2).</summary>
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Return && (e.KeyModifiers & KeyModifiers.Shift) == 0
            && DataContext is SessionViewModel { SendCommand: { CanExecute: true } send })
        {
            e.Handled = true;
            _ = send.ExecuteAsync();
        }
    }
}
