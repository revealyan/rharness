using System.Collections.ObjectModel;

namespace Rharness.Presentation.Session;

/// <summary>
/// Карточка «Изменения»: файлы ± за ход из <c>fileEdit</c> (features 10.4, 10.6), «открыть дифф» — <see cref="Open"/>
/// выбирает файл, view показывает его <c>Diff</c>. Новый ход (<see cref="BeginTurn"/>) начинает список заново;
/// повторная правка того же файла за ход суммируется (<see cref="FileChangeViewModel.Merge"/>).
/// </summary>
public sealed class ChangesCardViewModel : CardViewModelBase
{
    public ChangesCardViewModel() : base("Изменения")
    {
        OpenCommand = new ParameterCommand<FileChangeViewModel>(Open);
    }

    public ObservableCollection<FileChangeViewModel> Files { get; } = [];

    /// <summary>Клик по строке файла — открыть его дифф (команда для биндинга, параметр — файл).</summary>
    public ParameterCommand<FileChangeViewModel> OpenCommand { get; }

    private FileChangeViewModel? _selectedFile;

    /// <summary>Файл, чей дифф открыт сейчас.</summary>
    public FileChangeViewModel? SelectedFile
    {
        get => _selectedFile;
        private set => Set(ref _selectedFile, value);
    }

    public int FileCount => Files.Count;

    public int TotalAdded => Files.Sum(file => file.AddLines);

    public int TotalDeleted => Files.Sum(file => file.DelLines);

    public bool HasChanges => Files.Count > 0;

    /// <summary>«2 файла +5 −2» · «Нет правок».</summary>
    public string Summary => FileCount == 0
        ? "Нет правок"
        : $"{Formatting.Count(FileCount, "файл", "файла", "файлов")} +{TotalAdded} −{TotalDeleted}";

    /// <summary>Новый ход: правки прошлого хода больше не показываются.</summary>
    public void BeginTurn()
    {
        Files.Clear();
        SelectedFile = null;
        Refresh();
    }

    public void Add(FileChangeViewModel change)
    {
        var existing = Files.FirstOrDefault(file => string.Equals(file.Path, change.Path, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            Files.Add(change);
        }
        else
        {
            existing.Merge(change);
        }

        Refresh();
    }

    /// <summary>«Открыть дифф» файла.</summary>
    public void Open(FileChangeViewModel change) => SelectedFile = change;

    private void Refresh() => RaiseChanged(nameof(FileCount), nameof(TotalAdded), nameof(TotalDeleted), nameof(HasChanges), nameof(Summary));
}
