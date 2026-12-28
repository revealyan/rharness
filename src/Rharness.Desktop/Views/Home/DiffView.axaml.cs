using Avalonia;
using Avalonia.Controls;
using Rharness.Protocol;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Блок диффа: <see cref="Diff"/> (unified diff строкой — событие <c>fileEdit</c>) или <see cref="Files"/> (<see cref="FileDiff"/> —
/// <c>git/diff</c>/<c>git/show</c> панели «Git»; тот же DTO, в который <c>UnifiedDiff.Parse</c> разбирает строку события) → строки
/// <see cref="DiffLine"/> с номерами и цветом. Один код на транскрипт и виджет — features 1.10 / 3.6.
/// </summary>
public partial class DiffView : UserControl
{
    public static readonly StyledProperty<string?> DiffProperty =
        AvaloniaProperty.Register<DiffView, string?>(nameof(Diff));

    public static readonly StyledProperty<IReadOnlyList<FileDiff>?> FilesProperty =
        AvaloniaProperty.Register<DiffView, IReadOnlyList<FileDiff>?>(nameof(Files));

    /// <summary>Unified diff строкой; null/пусто — блок пустой.</summary>
    public string? Diff
    {
        get => GetValue(DiffProperty);
        set => SetValue(DiffProperty, value);
    }

    /// <summary>Структурированный дифф (файлы с хунками) — панель «Git»; null/пусто — блок пустой.</summary>
    public IReadOnlyList<FileDiff>? Files
    {
        get => GetValue(FilesProperty);
        set => SetValue(FilesProperty, value);
    }

    public DiffView() => InitializeComponent();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DiffProperty && List is { })
        {
            List.ItemsSource = DiffLinesBuilder.Parse(change.GetNewValue<string?>());
        }
        else if (change.Property == FilesProperty && List is { })
        {
            List.ItemsSource = DiffLinesBuilder.FromFileDiffs(change.GetNewValue<IReadOnlyList<FileDiff>?>());
        }
    }
}
