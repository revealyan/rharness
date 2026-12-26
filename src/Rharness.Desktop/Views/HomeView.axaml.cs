using System.ComponentModel;
using Avalonia.Controls;
using Rharness.Presentation;
using Rharness.Presentation.Shell;

namespace Rharness.Desktop.Views;

/// <summary>
/// Раскладка главной: ширина первой колонки — 252 (сайдбар) или 56 (рейка) по <see cref="ShellLayoutSettings.IsSidebarCollapsed"/>.
/// ColumnDefinition.Width не биндится — ставим из кода. Подписка — через DataContext (AppViewModel → Shell → Layout); Shell
/// появляется после подключения (и пересоздаётся при переподключении), поэтому слушаем и <see cref="AppViewModel.Shell"/>.
/// </summary>
public partial class HomeView : UserControl
{
    public const double SidebarWidth = 252;

    public const double RailWidth = 56;

    private AppViewModel? _app;
    private ShellLayoutSettings? _layout;

    public HomeView()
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

        DetachLayout();
        _app = DataContext as AppViewModel;
        if (_app is { } app)
        {
            app.PropertyChanged += OnAppChanged;
            AttachLayout(app.Shell?.Layout);
        }

        Apply();
    }

    private void OnAppChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(AppViewModel.Shell))
        {
            return;
        }

        DetachLayout();
        AttachLayout(_app?.Shell?.Layout);
        Apply();
    }

    private void AttachLayout(ShellLayoutSettings? layout)
    {
        _layout = layout;
        if (layout is not null)
        {
            layout.PropertyChanged += OnLayoutChanged;
        }
    }

    private void DetachLayout()
    {
        if (_layout is { } previous)
        {
            previous.PropertyChanged -= OnLayoutChanged;
        }

        _layout = null;
    }

    private void OnLayoutChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShellLayoutSettings.IsSidebarCollapsed))
        {
            Apply();
        }
    }

    private void Apply() => Columns.ColumnDefinitions[0].Width = new GridLength(_layout?.IsSidebarCollapsed == true ? RailWidth : SidebarWidth);
}
