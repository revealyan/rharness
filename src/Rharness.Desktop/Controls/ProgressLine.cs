using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

namespace Rharness.Desktop.Controls;

/// <summary>
/// Тонкая полоса прогресса (кадр C: «загрузка · 80 %»): <see cref="Percent"/> 0–100 (<c>null</c> + <see cref="IsIndeterminate"/>
/// — размер неизвестен, полоса бежит), справа — подпись <see cref="Text"/> («загрузка · 45%», «распаковка»).
/// Рисуется <see cref="ProgressBar"/> из темы: акцент на линии палитры, 4 px.
/// Невидимая полоса не анимируется: <see cref="IsRunning"/> (завязан ProgressBar шаблона) гаснет, когда контроль скрыт сам
/// или любым предком — иначе стилевая анимация темы держит таймер рендера и окно перерисовывает кадры вхолостую.
/// </summary>
public class ProgressLine : TemplatedControl
{
    public static readonly StyledProperty<double?> PercentProperty =
        AvaloniaProperty.Register<ProgressLine, double?>(nameof(Percent));

    public static readonly StyledProperty<bool> IsIndeterminateProperty =
        AvaloniaProperty.Register<ProgressLine, bool>(nameof(IsIndeterminate));

    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<ProgressLine, string?>(nameof(Text));

    /// <summary>Полоса реально бежит: <see cref="IsIndeterminate"/> и контроль виден (сам и все предки).</summary>
    public static readonly DirectProperty<ProgressLine, bool> IsRunningProperty =
        AvaloniaProperty.RegisterDirect<ProgressLine, bool>(nameof(IsRunning), line => line.IsRunning);

    private readonly List<IDisposable> _ancestorVisibility = new();
    private bool _isRunning;

    public ProgressLine()
    {
        Focusable = false;
        AttachedToVisualTree += (_, _) => TrackAncestors();
        DetachedFromVisualTree += (_, _) =>
        {
            UntrackAncestors();
            SetAndRaise(IsRunningProperty, ref _isRunning, false); // вне дерева полоса не бежит
        };
    }

    /// <summary>Проценты 0–100; null — неизвестно (тогда полоса — бегущая).</summary>
    public double? Percent
    {
        get => GetValue(PercentProperty);
        set => SetValue(PercentProperty, value);
    }

    /// <summary>Размер неизвестен — полоса бежит, не показывая долю.</summary>
    public bool IsIndeterminate
    {
        get => GetValue(IsIndeterminateProperty);
        set => SetValue(IsIndeterminateProperty, value);
    }

    /// <summary>Подпись справа; пустая — не показывается.</summary>
    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public bool IsRunning => _isRunning;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsIndeterminateProperty || change.Property == IsVisibleProperty)
        {
            UpdateRunning();
        }
    }

    /// <summary>
    /// Слежение за эффективной видимостью: <c>Visual.IsEffectivelyVisible</c> в Avalonia 11 не сообщает об изменении,
    /// поэтому подписываемся на IsVisible каждого предка и пересобираем подписки при (пере)подключении к дереву.
    /// </summary>
    private void TrackAncestors()
    {
        UntrackAncestors();
        for (Visual? ancestor = this.GetVisualParent(); ancestor is not null; ancestor = ancestor.GetVisualParent())
        {
            _ancestorVisibility.Add(ancestor.GetPropertyChangedObservable(IsVisibleProperty).Subscribe(new VisibilityObserver(this)));
        }

        UpdateRunning();
    }

    private void UntrackAncestors()
    {
        foreach (var subscription in _ancestorVisibility)
        {
            subscription.Dispose();
        }

        _ancestorVisibility.Clear();
    }

    private void UpdateRunning()
    {
        var visible = IsVisible;
        for (Visual? ancestor = this.GetVisualParent(); visible && ancestor is not null; ancestor = ancestor.GetVisualParent())
        {
            visible = ancestor.IsVisible;
        }

        SetAndRaise(IsRunningProperty, ref _isRunning, IsIndeterminate && visible);
    }

    private sealed class VisibilityObserver(ProgressLine line) : IObserver<AvaloniaPropertyChangedEventArgs>
    {
        public void OnNext(AvaloniaPropertyChangedEventArgs value) => line.UpdateRunning();

        public void OnError(Exception error)
        {
        }

        public void OnCompleted()
        {
        }
    }
}
