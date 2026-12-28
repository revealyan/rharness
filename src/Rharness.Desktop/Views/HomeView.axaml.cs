using System.ComponentModel;
using Avalonia.Controls;
using Rharness.Presentation;
using Rharness.Presentation.Shell;

namespace Rharness.Desktop.Views;

/// <summary>
/// Раскладка главной: ширина первой колонки — 252 (сайдбар) или 56 (рейка) по <see cref="ShellLayoutSettings.IsSidebarCollapsed"/>,
/// третья колонка (dock) — 392, а в узком окне 320 (&lt; 1200) или 280 (&lt; 1000) по <see cref="DockWidthFor"/> (R0.12b: при
/// MinWidth 960 колонка 392 съедала чат — 316 px, шапка накладывалась сама на себя). ColumnDefinition.Width не биндится —
/// ставим из кода. Подписка — через DataContext (AppViewModel → Shell → Layout); Shell появляется после подключения
/// (и пересоздаётся при переподключении), поэтому слушаем и <see cref="AppViewModel.Shell"/>; ширина окна — SizeChanged.
/// </summary>
public partial class HomeView : UserControl
{
    public const double SidebarWidth = 252;

    public const double RailWidth = 56;

    /// <summary>Колонка dock при широком окне (кадр H: колонка карточек).</summary>
    public const double DockWidth = 392;

    /// <summary>Колонка dock при окне уже <see cref="MediumWindowWidth"/>.</summary>
    public const double DockWidthMedium = 320;

    /// <summary>Колонка dock при окне уже <see cref="NarrowWindowWidth"/>.</summary>
    public const double DockWidthNarrow = 280;

    /// <summary>Ниже этой ширины окна dock сжимается до 320.</summary>
    public const double MediumWindowWidth = 1200;

    /// <summary>Ниже этой ширины окна dock сжимается до 280 (MinWidth окна 960 → чат 428 вместо 316).</summary>
    public const double NarrowWindowWidth = 1000;

    private AppViewModel? _app;
    private ShellLayoutSettings? _layout;

    public HomeView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach();
        SizeChanged += (_, _) => Apply();
    }

    /// <summary>Ширина колонки dock для окна этой ширины: 392 · 320 (&lt; 1200) · 280 (&lt; 1000).</summary>
    public static double DockWidthFor(double windowWidth) =>
        windowWidth < NarrowWindowWidth ? DockWidthNarrow : windowWidth < MediumWindowWidth ? DockWidthMedium : DockWidth;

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

    private void Apply()
    {
        Columns.ColumnDefinitions[0].Width = new GridLength(_layout?.IsSidebarCollapsed == true ? RailWidth : SidebarWidth);
        Columns.ColumnDefinitions[2].Width = new GridLength(DockWidthFor(Bounds.Width));
    }
}
