using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Rharness.Presentation;
using Rharness.Presentation.Shell;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Сайдбар: поле поиска получает фокус по запросу главной (Ctrl+F / Ctrl+K, кнопка лупы в рейке — <see cref="ShellViewModel.IsSearchOpen"/>);
/// Esc в поле — очистить поиск. Shell появляется после подключения (и пересоздаётся при переподключении), поэтому слушаем
/// и <see cref="AppViewModel.Shell"/>.
/// </summary>
public partial class SidebarView : UserControl
{
    private AppViewModel? _app;
    private ShellViewModel? _shell;

    public SidebarView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach();
    }

    private void Attach()
    {
        if (_app is { } previousApp)
        {
            previousApp.PropertyChanged -= OnAppChanged;
        }

        AttachShell(null);
        _app = DataContext as AppViewModel;
        if (_app is { } app)
        {
            app.PropertyChanged += OnAppChanged;
            AttachShell(app.Shell);
        }
    }

    private void OnAppChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppViewModel.Shell))
        {
            AttachShell(_app?.Shell);
        }
    }

    private void AttachShell(ShellViewModel? shell)
    {
        if (_shell is { } previous)
        {
            previous.PropertyChanged -= OnShellChanged;
        }

        _shell = shell;
        if (_shell is { } current)
        {
            current.PropertyChanged += OnShellChanged;
        }
    }

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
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
