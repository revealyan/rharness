using Avalonia;
using Avalonia.Controls;

namespace Rharness.Desktop.Views.Home;

/// <summary>Блок диффа: <see cref="Diff"/> (unified diff строкой) → строки <see cref="DiffLine"/> с номерами и цветом.</summary>
public partial class DiffView : UserControl
{
    public static readonly StyledProperty<string?> DiffProperty =
        AvaloniaProperty.Register<DiffView, string?>(nameof(Diff));

    /// <summary>Unified diff строкой; null/пусто — блок пустой.</summary>
    public string? Diff
    {
        get => GetValue(DiffProperty);
        set => SetValue(DiffProperty, value);
    }

    public DiffView() => InitializeComponent();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DiffProperty && List is { })
        {
            List.ItemsSource = DiffLinesBuilder.Parse(change.GetNewValue<string?>());
        }
    }
}
