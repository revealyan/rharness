using Avalonia.Controls;
using Avalonia.Input;
using Rharness.Presentation;
using Rharness.Presentation.Shell;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Сайдбар: поле поиска получает фокус по запросу главной (Ctrl+F / Ctrl+K, кнопка лупы в рейке — <see cref="ShellViewModel.IsSearchOpen"/>);
/// Esc в поле — очистить поиск.
/// </summary>
public partial class SidebarView : UserControl
{
    private ShellViewModel? _shell;

    public SidebarView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach();
    }

    private void Attach()
    {
        if (_shell is { } previous)
        {
            previous.PropertyChanged -= OnShellChanged;
        }

        _shell = (DataContext as AppViewModel)?.Shell;
        if (_shell is not null)
        {
            _shell.PropertyChanged += OnShellChanged;
        }
    }

    private void OnShellChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShellViewModel.IsSearchOpen) && _shell?.IsSearchOpen == true)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            _shell.IsSearchOpen = false; // запрос отработан
        }
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _shell is { IsSearching: true })
        {
            e.Handled = true;
            _shell.ClearSearch();
        }
    }
}
