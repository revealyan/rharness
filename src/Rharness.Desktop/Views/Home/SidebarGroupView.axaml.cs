using Avalonia.Controls;
using Avalonia.Input;
using Rharness.Presentation.Shell;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Группа сайдбара: правка имени (Enter — <c>CommitProjectRenameCommand</c>, Esc — <c>CancelProjectRenameCommand</c>,
/// поле получает фокус, когда правка открывается).
/// </summary>
public partial class SidebarGroupView : UserControl
{
    private ProjectGroupViewModel? _group;

    public SidebarGroupView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach();
    }

    private void Attach()
    {
        if (_group is { } previous)
        {
            previous.PropertyChanged -= OnGroupChanged;
        }

        _group = DataContext as ProjectGroupViewModel;
        if (_group is { } group)
        {
            group.PropertyChanged += OnGroupChanged;
        }
    }

    private void OnGroupChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ProjectGroupViewModel.IsRenaming) && _group?.IsRenaming == true)
        {
            RenameBox.Focus();
            RenameBox.SelectAll();
        }
    }

    private async void OnRenameKeyDown(object? sender, KeyEventArgs e)
    {
        if (_group is not { Shell: { } shell } group)
        {
            return;
        }

        if (e.Key == Key.Return && shell.CommitProjectRenameCommand.CanExecute(group))
        {
            e.Handled = true;
            shell.CommitProjectRenameCommand.Execute(group);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            shell.CancelProjectRenameCommand.Execute(group);
        }
    }
}
