using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Rharness.Presentation.Shell;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Строка сайдбара: двойной клик — переименовать (открывает сессию и правку имени в шапке чата); клик — открыть (команда кнопки).
/// Двойной клик по шеврону родителя — это «свернуть/развернуть» два раза, а не переименование: событие всплывает от шеврона
/// до строки, поэтому источник внутри шеврона игнорируем.
/// </summary>
public partial class SidebarRowView : UserControl
{
    public SidebarRowView() => InitializeComponent();

    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Visual source && Chevron.IsVisualAncestorOf(source))
        {
            return;
        }

        if (DataContext is SessionListItemViewModel { Shell: { } shell } row && shell.RenameSessionCommand.CanExecute(row))
        {
            shell.RenameSessionCommand.Execute(row);
        }
    }
}
