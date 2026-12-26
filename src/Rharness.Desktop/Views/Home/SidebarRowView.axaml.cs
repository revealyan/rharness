using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Rharness.Presentation.Shell;

namespace Rharness.Desktop.Views.Home;

/// <summary>Строка сайдбара: двойной клик — переименовать (открывает сессию и правку имени в шапке чата); клик — открыть (команда кнопки).</summary>
public partial class SidebarRowView : UserControl
{
    public SidebarRowView() => InitializeComponent();

    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is SessionListItemViewModel { Shell: { } shell } row && shell.RenameSessionCommand.CanExecute(row))
        {
            shell.RenameSessionCommand.Execute(row);
        }
    }
}
