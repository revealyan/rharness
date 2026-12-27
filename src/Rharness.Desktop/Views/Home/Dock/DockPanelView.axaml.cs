using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Rharness.Presentation.Shell;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Views.Home.Dock;

/// <summary>
/// Панель dock: рисует состояние <see cref="DockPanelViewModel"/> (перетаскивание — класс <c>drag</c>, метка вставки —
/// линии сверху/снизу) и держит содержимое «активным» (<see cref="IPanelActivation"/>) ровно пока панель показана
/// (сама и все предки видимы, не свернута) — панель «Процессы» по этому держит подписку <c>process/watch</c>.
/// Эффективная видимость в Avalonia 11 не уведомляет — как в <c>ProgressLine</c>, следим за IsVisible предков.
/// </summary>
public partial class DockPanelView : UserControl
{
    private readonly List<IDisposable> _ancestorVisibility = [];
    private DockPanelViewModel? _panel;
    private object? _activeContent;

    public DockPanelView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach();
        AttachedToVisualTree += (_, _) => TrackAncestors();
        DetachedFromVisualTree += (_, _) =>
        {
            UntrackAncestors();
            UpdateActivation();
        };
    }

    /// <summary>Шапка — за неё тянут (хост проверяет источник события); кнопки шапки перетаскивание не начинают.</summary>
    public Grid Handle => DragHandle;

    private void Attach()
    {
        if (_panel is { } previous)
        {
            previous.PropertyChanged -= OnPanelChanged;
        }

        _panel = DataContext as DockPanelViewModel;
        if (_panel is { } panel)
        {
            panel.PropertyChanged += OnPanelChanged;
        }

        Refresh();
        UpdateActivation();
    }

    private void OnPanelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DockPanelViewModel.IsDragging) or nameof(DockPanelViewModel.IsDropBefore) or nameof(DockPanelViewModel.IsDropAfter))
        {
            Refresh();
        }
        else if (e.PropertyName is nameof(DockPanelViewModel.IsCollapsed) or nameof(DockPanelViewModel.Content))
        {
            UpdateActivation();
        }
    }

    private void Refresh()
    {
        var panel = _panel;
        Root.Classes.Set("drag", panel?.IsDragging == true);
        DropTop.IsVisible = panel?.IsDropBefore == true;
        DropBottom.IsVisible = panel?.IsDropAfter == true;
    }

    private void TrackAncestors()
    {
        UntrackAncestors();
        _ancestorVisibility.Add(this.GetPropertyChangedObservable(IsVisibleProperty).Subscribe(new VisibilityObserver(this)));
        for (Visual? ancestor = this.GetVisualParent(); ancestor is not null; ancestor = ancestor.GetVisualParent())
        {
            _ancestorVisibility.Add(ancestor.GetPropertyChangedObservable(IsVisibleProperty).Subscribe(new VisibilityObserver(this)));
        }

        UpdateActivation();
    }

    private void UntrackAncestors()
    {
        foreach (var subscription in _ancestorVisibility)
        {
            subscription.Dispose();
        }

        _ancestorVisibility.Clear();
    }

    private bool IsShownInTree()
    {
        for (Visual? visual = this; visual is not null; visual = visual.GetVisualParent())
        {
            if (visual is Control { IsVisible: false })
            {
                return false;
            }
        }

        return this.GetVisualParent() is not null; // вне дерева — не показана
    }

    private void UpdateActivation()
    {
        var content = _panel?.Content;
        var show = content is IPanelActivation && _panel is { IsCollapsed: false } && IsShownInTree();
        if (!ReferenceEquals(content, _activeContent) || !show)
        {
            if (_activeContent is IPanelActivation previous)
            {
                previous.Deactivate();
            }

            _activeContent = null;
        }

        if (show && _activeContent is null && content is IPanelActivation activation)
        {
            _activeContent = content;
            activation.Activate();
        }
    }

    private sealed class VisibilityObserver(DockPanelView view) : IObserver<AvaloniaPropertyChangedEventArgs>
    {
        public void OnNext(AvaloniaPropertyChangedEventArgs value) => view.UpdateActivation();

        public void OnError(Exception error)
        {
        }

        public void OnCompleted()
        {
        }
    }
}
