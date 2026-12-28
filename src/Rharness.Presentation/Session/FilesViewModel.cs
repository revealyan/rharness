using System.Collections.ObjectModel;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Панель «Файлы» (features 3.5, R0.7b): дерево проекта и просмотр выбранного файла. Пока панель показана —
/// <c>files/watch</c> (изменения — <c>files/changed</c>, дерево перечитывается с сохранением раскрытых), при скрытии —
/// <c>files/unwatch</c>. Дерево ленивое: <c>files/tree</c> приходит плоским списком целиком (до 20 000 записей), дети
/// каталога строятся при первом раскрытии (<see cref="Toggle"/>). Клик по файлу — <see cref="Preview"/>: текст/Markdown
/// читаются <c>files/read</c>, картинка — <c>files/image</c>; PDF и видео — «открыть внешним» (вид). Файлы:
/// тело (активация, слежение, обновление) · .Tree (дерево из плоского списка) · .Preview (просмотр файла).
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
    private string _statusText = string.Empty;
    private bool _hasError;
    private FileNodeViewModel? _selected;
    private FilePreviewViewModel? _preview;
    private bool _truncated;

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

    private bool _isLoaded;

    /// <summary>Дерево прочитано хотя бы раз — дерево показано; иначе — только строка состояния.</summary>
    public bool IsLoaded
    {
        get => _isLoaded;
        private set => Set(ref _isLoaded, value);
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

    /// <summary>Новый проект (чистый контекст) — пустое дерево.</summary>
    public void Reset()
    {
        Roots.Clear();
        Rows.Clear();
        ByParent = null;
        Selected = null;
        Preview = null;
        IsLoaded = false;
        _truncated = false;
        SetStatus(string.Empty, false);
    }

    private async Task StartAsync(int generation)
    {
        if (_client is null || _projectPath() is not { Length: > 0 } path)
        {
            SetStatus(string.Empty, false);
            return;
        }

        try
        {
            await LoadTreeAsync(path, generation).ConfigureAwait(false);
            if (generation != _generation)
            {
                return; // пока читали, панель скрыли
            }

            await _client.Files.WatchAsync(path).ConfigureAwait(false);
            if (generation != _generation)
            {
                await UnwatchAsync(path).ConfigureAwait(false); // пока подписывались, панель скрыли
                return;
            }

            _watched = path;
        }
        catch (Exception e)
        {
            _dispatcher.Post(() =>
            {
                if (generation == _generation)
                {
                    SetStatus(ErrorText.Describe(e), true);
                }
            });
        }
    }

    /// <summary><c>files/changed</c>: дерево перечитывается (плоский список, раскрытые сохраняются); показанный файл
    /// изменился — просмотр заново. Пустой <paramref name="paths"/> — изменений слишком много, тоже перечитываем.</summary>
    private async Task RefreshAsync(string[] paths)
    {
        if (_client is null || _projectPath() is not { } path)
        {
            return;
        }

        var shown = Preview?.Path;
        try
        {
            await LoadTreeAsync(path, _generation).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // не перечиталось — оставляем как есть, следующее изменение попробует снова
        }

        // дерево применится в dispatcher раньше этого вызова (ApplyTree запощен первым, очередь FIFO)
        if (shown is { } file && Preview is { NeedsContent: true } && (paths.Length == 0 || paths.Contains(file)))
        {
            _dispatcher.Post(() =>
            {
                if (Preview?.Path == file && Roots.SelectMany(Descendants).FirstOrDefault(node => node.Path == file) is { } node)
                {
                    _ = ShowPreviewAsync(node);
                }
            });
        }
    }

    private void StopWatching()
    {
        if (_watched is { } path)
        {
            _watched = null;
            _ = UnwatchAsync(path);
        }
    }

    private async Task UnwatchAsync(string path)
    {
        try
        {
            if (_client is not null)
            {
                await _client.Files.UnwatchAsync(path).ConfigureAwait(false);
            }
        }
        catch (Exception)
        {
            // канал закрыт или проект ушёл — подписка погаснет сама
        }
    }

    private void SetStatus(string text, bool error)
    {
        HasError = error;
        StatusText = text;
    }
}
