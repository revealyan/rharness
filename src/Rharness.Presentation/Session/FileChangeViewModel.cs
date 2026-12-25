namespace Rharness.Presentation.Session;

/// <summary>
/// Правка одного файла из события <c>fileEdit</c>: путь, счётчики ± и unified diff строкой. Живёт в шаге группы
/// (<see cref="ToolStepItem.FileEdit"/>) и в карточке «Изменения» (<see cref="ChangesCardViewModel"/>);
/// повторная правка того же файла за ход — <see cref="Merge"/>: счётчики суммируются, показывается последний дифф.
/// </summary>
public sealed class FileChangeViewModel(string toolCallId, string path, int addLines, int delLines, string diff, DateTime at)
    : ViewModelBase
{
    private int _addLines = addLines;
    private int _delLines = delLines;
    private string _diff = diff;

    public string ToolCallId { get; } = toolCallId;

    public string Path { get; } = path;

    public DateTime At { get; } = at;

    public int AddLines
    {
        get => _addLines;
        private set => Set(ref _addLines, value);
    }

    public int DelLines
    {
        get => _delLines;
        private set => Set(ref _delLines, value);
    }

    public string Diff
    {
        get => _diff;
        private set => Set(ref _diff, value);
    }

    /// <summary>«+3 −1».</summary>
    public string Stats => $"+{AddLines} −{DelLines}";

    /// <summary>Имя файла без каталога (для строки списка; разделитель — любой).</summary>
    public string FileName => System.IO.Path.GetFileName(Path.Replace('\\', '/'));

    /// <summary>Складывает более позднюю правку того же файла: ± суммируются, дифф — последний.</summary>
    public void Merge(FileChangeViewModel newer)
    {
        AddLines += newer.AddLines;
        DelLines += newer.DelLines;
        Diff = newer.Diff;
        OnPropertyChanged(nameof(Stats));
    }
}
