using Avalonia.Controls;
using Rharness.Presentation;
using Rharness.Presentation.Shell;

namespace Rharness.Desktop.Views;

/// <summary>
/// Раскладка главной: ширина первой колонки — 252 (сайдбар) или 56 (рейка) по <see cref="ShellLayoutSettings.IsSidebarCollapsed"/>.
/// ColumnDefinition.Width не биндится — ставим из кода; подписка — через DataContext (AppViewModel → Shell → Layout), Shell
/// пересоздаётся при переподключении.
/// </summary>
public partial class MainView : UserControl
{
    public const double SidebarWidth = 252;

    public const double RailWidth = 56;

    private ShellLayoutSettings? _layout;

    public MainView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach();
    }

    private void Attach()
    {
        if (_layout is { } previous)
        {
            previous.PropertyChanged -= OnLayoutChanged;
        }

        _layout = (DataContext as AppViewModel)?.Shell?.Layout;
        if (_layout is { } layout)
        {
            layout.PropertyChanged += OnLayoutChanged;
        }

        Apply();
    }

    private void OnLayoutChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShellLayoutSettings.IsSidebarCollapsed))
        {
            Apply();
        }
    }

    private void Apply() => Columns.ColumnDefinitions[0].Width = new GridLength(_layout?.IsSidebarCollapsed == true ? RailWidth : SidebarWidth);
}
