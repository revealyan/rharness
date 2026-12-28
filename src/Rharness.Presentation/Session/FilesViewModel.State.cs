namespace Rharness.Presentation.Session;

/// <summary>Состояние панели «Файлы»: выбранная строка, строка состояния (число записей / ошибка), «дерево прочитано».</summary>
public sealed partial class FilesViewModel
{
    private FilePreviewViewModel? _preview;
    private FileNodeViewModel? _selected;
    private string _statusText = string.Empty;
    private bool _hasError;
    private bool _isLoaded;
    private bool _truncated;

    /// <summary>Строка дерева, которую кликнули последней (подсветка).</summary>
    public FileNodeViewModel? Selected
    {
        get => _selected;
        private set => Set(ref _selected, value);
    }

    /// <summary>«12 записей» · «… · обрезано по лимиту» · текст ошибки.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value);
    }

    /// <summary>Ошибка дерева (папка не найдена, канал) — строка красным.</summary>
    public bool HasError
    {
        get => _hasError;
        private set => Set(ref _hasError, value);
    }

    /// <summary>Дерево прочитано хотя бы раз — дерево показано; иначе — только строка состояния.</summary>
    public bool IsLoaded
    {
        get => _isLoaded;
        private set => Set(ref _isLoaded, value);
    }

    /// <summary>Список обрезан по лимиту супервизора (20 000 записей).</summary>
    public bool Truncated
    {
        get => _truncated;
        private set => Set(ref _truncated, value);
    }

    private void SetStatus(string text, bool error)
    {
        HasError = error;
        StatusText = text;
    }

    private string DescribeTree(int count) =>
        Formatting.Count(count, "запись", "записи", "записей") + (Truncated ? " · обрезано по лимиту" : string.Empty);
}
