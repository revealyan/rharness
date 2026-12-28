using System.Collections.ObjectModel;
using Rharness.Client;

namespace Rharness.Presentation.Session;

/// <summary>
/// Панель «Файлы» (features 3.5, R0.7b): дерево проекта и просмотр выбранного файла. Пока панель показана —
/// <c>files/watch</c> (изменения — <c>files/changed</c>, дерево перечитывается с сохранением раскрытых), при скрытии —
/// <c>files/unwatch</c>. Дерево ленивое: <c>files/tree</c> приходит плоским списком целиком (до 20 000 записей), дети
/// каталога строятся при первом раскрытии (<see cref="Toggle"/>). Клик по файлу — <see cref="Preview"/>: текст/Markdown
/// читаются <c>files/read</c>, картинка — <c>files/image</c>; PDF и видео — «открыть внешним» (вид). Файлы:
/// тело (жизненный цикл) · .State (выбор, состояние) · .Tree (дерево из плоского списка) · .Rows (видимые строки)
/// · .Watch (слежение) · .Preview (просмотр файла).
/// </summary>
public sealed partial class FilesViewModel : ViewModelBase, IPanelActivation
{
    private readonly SupervisorClient? _client;
    private readonly IUiDispatcher _dispatcher;
    private readonly Func<string?> _projectPath;
    private readonly Action<string, string>? _openExternal;
    private bool _active;
    private string? _watched;
    private int _generation;

    public FilesViewModel(SupervisorClient? client, IUiDispatcher dispatcher, Func<string?> projectPath, Action<string, string>? openExternal = null)
    {
        _client = client;
        _dispatcher = dispatcher;
        _projectPath = projectPath;
        _openExternal = openExternal;
        ToggleCommand = new ParameterCommand<FileNodeViewModel>(Toggle);
        OpenCommand = new ParameterCommand<FileNodeViewModel>(Open);
        OpenExternalCommand = new ParameterCommand<FileNodeViewModel>(node => OpenExternal(node.Path));
        OpenPreviewExternalCommand = new ParameterCommand<FilePreviewViewModel>(preview => OpenExternal(preview.Path));
        if (client is null)
        {
            return; // view-model без канала (тесты)
        }

        client.Files.Changed += notification =>
        {
            if (_active && notification.ProjectPath == _watched)
            {
                _dispatcher.Post(() => _ = RefreshAsync(notification.Paths));
            }
        };
    }

    /// <summary>Корень дерева — один узел (папка проекта).</summary>
    public ObservableCollection<FileNodeViewModel> Roots { get; } = [];

    /// <summary>Файл, чей просмотр открыт (под деревом); null — ничего не выбрано.</summary>
    public FilePreviewViewModel? Preview
    {
        get => _preview;
        private set => Set(ref _preview, value);
    }

    public ParameterCommand<FileNodeViewModel> ToggleCommand { get; }

    public ParameterCommand<FileNodeViewModel> OpenCommand { get; }

    /// <summary>Открыть узел внешним приложением (файл — как обычно в системе, каталог — в explorer).</summary>
    public ParameterCommand<FileNodeViewModel> OpenExternalCommand { get; }

    /// <summary>«Открыть внешним» в области просмотра (PDF, видео).</summary>
    public ParameterCommand<FilePreviewViewModel> OpenPreviewExternalCommand { get; }

    /// <summary>Проекта нет (черновик без папки) — приглашение вместо дерева.</summary>
    public bool HasProject => !string.IsNullOrEmpty(_projectPath());

    /// <summary>Панель показана (и не свернута) — дерево и подписка.</summary>
    public void Activate()
    {
        if (_active)
        {
            return;
        }

        _active = true;
        _ = StartAsync(++_generation);
    }

    /// <summary>Панель скрыта, свернута или ушла из колонки — подписку гасим.</summary>
    public void Deactivate()
    {
        _active = false;
        _generation++;
        StopWatching();
    }

    /// <summary>Проект сессии сменился — дерево заново, просмотр закрыт.</summary>
    public void Rebind()
    {
        Reset();
        if (_active)
        {
            Deactivate();
            Activate();
        }
    }

    /// <summary>Новый проект (чистый контекст) — пустое дерево. Папка могла появиться или уйти — вид пересчитывает
    /// «Выберите папку проекта…» / дерево: <see cref="HasProject"/> вычисляемое, без уведомления не пересчитывалось
    /// (находка R0.7b: живьём показывались и строка, и дерево).</summary>
    public void Reset()
    {
        Roots.Clear();
        Rows.Clear();
        ByParent = null;
        Selected = null;
        Preview = null;
        IsLoaded = false;
        Truncated = false;
        SetStatus(string.Empty, false);
        OnPropertyChanged(nameof(HasProject));
    }
}
