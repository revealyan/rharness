using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using Rharness.Presentation;
using Rharness.Presentation.Shell;
using Rharness.Desktop.Views.Home.Dock;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Хост dock: перетаскивание панели за шапку по образцу BD2 (Perimeter v1 Panel.tsx) — на PointerPressed по шапке
/// (не по кнопкам) захват указателя, сдвиг больше 6 px включает перетаскивание (панель полупрозрачна), PointerMoved
/// считает метку вставки по серединам показанных панелей, PointerReleased фиксирует (<see cref="DockViewModel.EndDrag"/>)
/// или отменяет, если указатель ушёл из колонки. Не <c>DragDrop.DoDragDrop</c>: тот требует OLE и блокирует поток.
/// </summary>
public partial class DockView : UserControl
{
    private const double DragThreshold = 6; // px — как в BD2: раньше этого клик по шапке ничего не значит

    private DockViewModel? _dock;
    private DragState? _drag;

    private AppViewModel? _app;

    public DockView()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, OnPressed);
        AddHandler(PointerMovedEvent, OnMoved);
        AddHandler(PointerReleasedEvent, OnReleased);
        DataContextChanged += (_, _) => Attach();
    }

    private DockViewModel? Dock => (DataContext as AppViewModel)?.Shell?.Dock;

    /// <summary>Shell появляется после подключения (и пересоздаётся при переподключении) — слушаем и <see cref="AppViewModel.Shell"/>.</summary>
    private void Attach()
    {
        if (_app is { } previousApp)
        {
            previousApp.PropertyChanged -= OnAppChanged;
        }

        _app = DataContext as AppViewModel;
        if (_app is { } app)
        {
            app.PropertyChanged += OnAppChanged;
        }

        AttachDock();
    }

    private void OnAppChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppViewModel.Shell))
        {
            AttachDock();
        }
    }

    /// <summary>Панель, которую тянут (для тестов); null — перетаскивания нет.</summary>
    public DockPanelViewModel? DraggingPanel => _drag?.Active == true ? _drag.Panel : null;

    private void AttachDock()
    {
        if (_dock is { } previous)
        {
            foreach (var panel in previous.Panels)
            {
                panel.PropertyChanged -= OnPanelChanged;
            }
        }

        _dock = Dock;
        if (_dock is { } dock)
        {
            foreach (var panel in dock.Panels)
            {
                panel.PropertyChanged += OnPanelChanged;
            }
        }

        UpdateTabs();
    }

    /// <summary>Вкладка откреплённой панели скрылась («✕» в её поповере) — поповер этой вкладки закрываем; строка вкладок показана, пока есть хоть одна.</summary>
    private void OnPanelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(DockPanelViewModel.IsTab))
        {
            return;
        }

        UpdateTabs();
        if (sender is not DockPanelViewModel { IsTab: false } panel || Tabs.ContainerFromItem(panel) is not { } container)
        {
            return;
        }

        foreach (var button in container.GetVisualDescendants().OfType<Button>())
        {
            if (button.Flyout is { IsOpen: true } flyout)
            {
                flyout.Hide();
            }
        }
    }

    private void UpdateTabs() => Tabs.IsVisible = _dock?.Panels.Any(panel => panel.IsTab) == true;

    private void OnPressed(object? sender, PointerEventArgs e)
    {
        if (e.Source is not Visual source || source.FindAncestorOfType<DockPanelView>() is not { } view
            || view.DataContext is not DockPanelViewModel { IsShown: true } panel
            || !(ReferenceEquals(source, view.Handle) || view.Handle.IsVisualAncestorOf(source)))
        {
            return;
        }

        // кнопки шапки («±», «✕») — не ручка перетаскивания
        for (Visual? node = source; node is not null && !ReferenceEquals(node, view.Handle); node = node.GetVisualParent())
        {
            if (node is Button)
            {
                return;
            }
        }

        _drag = new DragState(view, panel, e.Pointer, e.GetPosition(this));
        e.Pointer.Capture(this);
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (_drag is null || !ReferenceEquals(e.Pointer, _drag.Pointer) || Dock is not { } dock)
        {
            return;
        }

        var position = e.GetPosition(this);
        if (!_drag.Active)
        {
            if (Math.Abs(position.Y - _drag.Start.Y) < DragThreshold && Math.Abs(position.X - _drag.Start.X) < DragThreshold)
            {
                return;
            }

            _drag.Active = true;
            dock.StartDrag(_drag.Panel.Key);
        }

        dock.SetDropTarget(TargetKey(dock, position.Y));
    }

    private void OnReleased(object? sender, PointerEventArgs e)
    {
        if (_drag is null || !ReferenceEquals(e.Pointer, _drag.Pointer))
        {
            return;
        }

        e.Pointer.Capture(null);
        if (_drag.Active)
        {
            var position = e.GetPosition(this);
            var inside = position.X >= 0 && position.X <= Bounds.Width && position.Y >= 0 && position.Y <= Bounds.Height;
            Dock?.EndDrag(inside);
        }

        _drag = null;
    }

    /// <summary>Панель, перед которой встанет перетаскиваемая: первая показанная, у которой указатель выше середины; null — в конец.</summary>
    private string? TargetKey(DockViewModel dock, double y)
    {
        foreach (var panel in dock.Panels)
        {
            if (!panel.IsShown || panel.IsDragging || Panels.ContainerFromItem(panel) is not { } container
                || container.TranslatePoint(new Point(0, 0), this) is not { } top)
            {
                continue;
            }

            if (y < top.Y + container.Bounds.Height / 2)
            {
                return panel.Key;
            }
        }

        return null;
    }

    private sealed class DragState(DockPanelView view, DockPanelViewModel panel, IPointer pointer, Point start)
    {
        public DockPanelView View { get; } = view;

        public DockPanelViewModel Panel { get; } = panel;

        public IPointer Pointer { get; } = pointer;

        public Point Start { get; } = start;

        public bool Active { get; set; }
    }
}
