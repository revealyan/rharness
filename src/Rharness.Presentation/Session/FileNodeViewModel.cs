using System.Collections.ObjectModel;

namespace Rharness.Presentation.Session;

/// <summary>
/// Узел дерева файлов (панель «Файлы», features 3.5): каталог или файл. Дети каталога строит <see cref="FilesViewModel"/>
/// из плоского списка <c>files/tree</c> при первом раскрытии (<see cref="IsExpanded"/>), поэтому большое дерево не
/// разворачивается в контролы целиком. Каталог без детей после раскрытия — «пустой» (<see cref="IsEmptyDirectory"/>).
/// </summary>
public sealed class FileNodeViewModel : ViewModelBase
{
    private bool _isExpanded;
    private bool _childrenBuilt;

    public FileNodeViewModel(string path, FileEntryKind kind, long? size, bool ignored = false)
    {
        Path = path;
        Kind = kind;
        Size = size;
        Ignored = ignored;
    }

    /// <summary>Путь с <c>/</c> относительно корня проекта; у корня — пустая строка.</summary>
    public string Path { get; }

    public FileEntryKind Kind { get; }

    public long? Size { get; }

    /// <summary>Под .gitignore — строка тусклая (каталоги вроде <c>node_modules/</c> идут одной записью).</summary>
    public bool Ignored { get; }

    public bool IsDirectory => Kind == FileEntryKind.Directory;

    /// <summary>Имя корня — папка проекта из <c>tree.root</c>; у остальных пусто (имя — из пути).</summary>
    public string? DisplayName { get; init; }

    /// <summary>Имя без каталога; у корня — имя папки проекта или «Проект».</summary>
    public string Name => Path.Length == 0 ? DisplayName ?? "Проект" : Path[(Path.LastIndexOf('/') + 1)..];

    /// <summary>Уровень вложенности (отступ 14 px за уровень); корень — 0.</summary>
    public int Depth => Path.Count(c => c == '/') + (Path.Length == 0 ? 0 : 1);

    /// <summary>Шапка подзаголовка/подсказки: размер файла («1,5 КБ») или число детей; пусто для каталога без детей.</summary>
    public string SizeText => Size is { } bytes ? Formatting.Bytes(bytes) : string.Empty;

    public ObservableCollection<FileNodeViewModel> Children { get; } = [];

    /// <summary>Раскрыт (шеврон вниз); у файла всегда false.</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    /// <summary>Дети уже построены из плоского списка (повторно не строим).</summary>
    public bool ChildrenBuilt
    {
        get => _childrenBuilt;
        set => Set(ref _childrenBuilt, value);
    }

    /// <summary>Каталог раскрыли, детей нет (пустой или всё внутри исключено).</summary>
    public bool IsEmptyDirectory => IsDirectory && ChildrenBuilt && Children.Count == 0;
}

public enum FileEntryKind { Directory, File }
