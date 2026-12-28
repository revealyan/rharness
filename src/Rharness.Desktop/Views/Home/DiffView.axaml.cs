using Avalonia;
using Avalonia.Controls;
using Rharness.Protocol;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Блок диффа: <see cref="Diff"/> (unified diff строкой — событие <c>fileEdit</c>) или <see cref="File"/>/<see cref="Files"/>
/// (<see cref="FileDiff"/> — <c>git/diff</c>/<c>git/show</c> панели «Git»; тот же DTO, в который <c>UnifiedDiff.Parse</c> разбирает
/// строку события) → строки <see cref="DiffLine"/> с номерами и цветом. Один код на транскрипт и виджет — features 1.10 / 3.6.
/// </summary>
public partial class DiffView : UserControl
{
    public static readonly StyledProperty<string?> DiffProperty =
        AvaloniaProperty.Register<DiffView, string?>(nameof(Diff));

    public static readonly StyledProperty<FileDiff?> FileProperty =
        AvaloniaProperty.Register<DiffView, FileDiff?>(nameof(File));

    public static readonly StyledProperty<IReadOnlyList<FileDiff>?> FilesProperty =
        AvaloniaProperty.Register<DiffView, IReadOnlyList<FileDiff>?>(nameof(Files));

    /// <summary>Unified diff строкой; null/пусто — блок пустой.</summary>
    public string? Diff
    {
        get => GetValue(DiffProperty);
        set => SetValue(DiffProperty, value);
    }

    /// <summary>Один файл диффа (панель «Git» рисует заголовок файла над блоком).</summary>
    public FileDiff? File
    {
        get => GetValue(FileProperty);
        set => SetValue(FileProperty, value);
    }

    /// <summary>Несколько файлов одним блоком (заголовки не выводятся).</summary>
    public IReadOnlyList<FileDiff>? Files
    {
        get => GetValue(FilesProperty);
        set => SetValue(FilesProperty, value);
    }

    public DiffView() => InitializeComponent();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (List is not { } list)
        {
            return;
        }

        if (change.Property == DiffProperty)
        {
            list.ItemsSource = DiffLinesBuilder.Parse(change.GetNewValue<string?>());
        }
        else if (change.Property == FileProperty)
        {
            list.ItemsSource = DiffLinesBuilder.FromFileDiffs(change.GetNewValue<FileDiff?>() is { } file ? [file] : null);
        }
        else if (change.Property == FilesProperty)
        {
            list.ItemsSource = DiffLinesBuilder.FromFileDiffs(change.GetNewValue<IReadOnlyList<FileDiff>?>());
        }
    }
}
