using Avalonia.Controls;
using Avalonia.Interactivity;
using Rharness.Presentation;
using Rharness.Presentation.Shell;

namespace Rharness.Desktop.Views.Home;

public partial class SidebarView : UserControl
{
    public SidebarView() => InitializeComponent();

    /// <summary>Клик по строке — открыть сессию. У ShellViewModel нет команды открытия (Open — метод), поэтому код-бихайнд.</summary>
    private void OnSessionClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: SessionListItemViewModel item } && DataContext is AppViewModel { Shell: { } shell })
        {
            shell.Open(item);
        }
    }
}
