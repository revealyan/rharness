using System.ComponentModel;
using Rharness.Presentation.Session;

namespace Rharness.Presentation.Shell;

/// <summary>
/// Дескриптор панели dock (R0.6b): регистрация по ключу. Хост (<c>DockView</c>) рисует шапку из <see cref="Title"/> и
/// <see cref="Icon"/> (ключ геометрии <c>Icon*</c> темы «Стекло»), содержимое — <see cref="Content"/>(панели сессии).
/// Новая панель = запись в <see cref="PanelCatalog"/> + view-model содержимого + DataTemplate в Desktop; хост не правится.
/// </summary>
/// <param name="Content">Резолвер содержимого из панелей активной сессии; null — панели ещё нет («позже», только в меню).</param>
/// <param name="DefaultVisible">Видна в колонке, пока человек не менял раскладку (R0.7b: «Файлы» и «Git» выключены — включаются через «+»).</param>
public sealed record PanelDescriptor(string Key, string Title, string Icon, Func<SessionPanelsViewModel, object?>? Content = null, bool DefaultVisible = true);

/// <summary>
/// Реестр панелей. «Позже» (терминал) — без резолвера: в колонке их нет, в меню «+» — тусклые. «Браузер» (R0.9a) — как
/// «Файлы»/«Git»: выключен по умолчанию, включается через «+ Панель».
/// </summary>
public static class PanelCatalog
{
    public static readonly IReadOnlyList<PanelDescriptor> Panels =
    [
        new("changes", "Изменения", "Diff", panels => panels.Changes),
        new("process", "Процесс", "Server", panels => panels.Process),
        new("processes", "Процессы и порты", "Gauge", panels => panels.Processes),
        new("context", "Контекст", "Ring", panels => panels.Context),
        new("files", "Файлы", "File", panels => panels.Files, DefaultVisible: false),
        new("git", "Git", "Git", panels => panels.Git, DefaultVisible: false),
        new("browser", "Браузер", "App", panels => panels.Browser, DefaultVisible: false),
    ];

    public static readonly IReadOnlyList<PanelDescriptor> Later =
    [
        new("terminal", "Терминал", "Term"),
    ];
}

/// <summary>
/// Панель колонки: заголовок 32 px (иконка · название · «±» · «✕») + содержимое. Видимость и «закреплено» — раскладка
/// (<see cref="ShellLayout.Panels"/>); откреплённая панель — вкладка внизу колонки (<see cref="IsTab"/>), её содержимое
/// открывается поверх. Перетаскивание — состояние <see cref="IsDragging"/> и метки <see cref="IsDropBefore"/>/<see cref="IsDropAfter"/>
/// (ставит <see cref="DockViewModel"/>, вид только рисует). Каждое изменение флагов Dock пишет в раскладку.
/// </summary>
public sealed class DockPanelViewModel : ViewModelBase
{
    private bool _isVisible = true;
    private bool _isPinned = true;
    private bool _isCollapsed;
    private bool _isDragging;
    private bool _isDropBefore;
    private bool _isDropAfter;
    private object? _content;
    private string? _subtitle;
    private INotifyPropertyChanged? _subtitleSource;

    public DockPanelViewModel(PanelDescriptor descriptor, PanelLayout? saved)
    {
        Descriptor = descriptor;
        _isVisible = descriptor.DefaultVisible; // без сохранённой раскладки — дефолт дескриптора (R0.7b: новые панели выключены)
        if (saved is { } s)
        {
            _isVisible = s.Visible;
            _isPinned = s.Pinned;
            _isCollapsed = s.Collapsed;
        }

        ToggleCommand = new RharnessCommand(() => Set(() => IsCollapsed = !IsCollapsed));
        HideCommand = new RharnessCommand(() => Set(() => IsVisible = false));
        PinCommand = new RharnessCommand(() => Set(() => IsPinned = true));
        UnpinCommand = new RharnessCommand(() => Set(() => IsPinned = false));
    }

    public PanelDescriptor Descriptor { get; }

    public string Key => Descriptor.Key;

    public string Title => Descriptor.Title;

    /// <summary>Ключ иконки темы (<c>Diff</c> → <c>IconDiff</c>).</summary>
    public string Icon => Descriptor.Icon;

    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            if (Set(ref _isVisible, value))
            {
                RaiseChanged(nameof(IsShown), nameof(IsTab));
            }
        }
    }

    /// <summary>Закреплена в колонке; откреплённая — вкладка внизу.</summary>
    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (Set(ref _isPinned, value))
            {
                RaiseChanged(nameof(IsShown), nameof(IsTab));
            }
        }
    }

    public bool IsCollapsed
    {
        get => _isCollapsed;
        set => Set(ref _isCollapsed, value);
    }

    /// <summary>Видима и закреплена — стоит в колонке.</summary>
    public bool IsShown => IsVisible && IsPinned;

    /// <summary>Видима, но откреплена — вкладка внизу колонки.</summary>
    public bool IsTab => IsVisible && !IsPinned;

    public bool IsDragging
    {
        get => _isDragging;
        internal set => Set(ref _isDragging, value);
    }

    public bool IsDropBefore
    {
        get => _isDropBefore;
        internal set => Set(ref _isDropBefore, value);
    }

    public bool IsDropAfter
    {
        get => _isDropAfter;
        internal set => Set(ref _isDropAfter, value);
    }

    /// <summary>Содержимое из панелей активной сессии (резолвер дескриптора); null — сессии нет или панели нет.</summary>
    public object? Content
    {
        get => _content;
        internal set
        {
            if (!Set(ref _content, value))
            {
                return;
            }

            if (_subtitleSource is { } previous)
            {
                previous.PropertyChanged -= OnSubtitleChanged;
            }

            _subtitleSource = value as INotifyPropertyChanged;
            if (_subtitleSource is { } source)
            {
                source.PropertyChanged += OnSubtitleChanged;
            }

            Subtitle = (value as IPanelSubtitle)?.Subtitle;
        }
    }

    /// <summary>Подзаголовок шапки от содержимого (<see cref="IPanelSubtitle"/>); null — пусто.</summary>
    public string? Subtitle
    {
        get => _subtitle;
        private set => Set(ref _subtitle, value);
    }

    /// <summary>«±»: свернуть/развернуть содержимое (шапка остаётся).</summary>
    public RharnessCommand ToggleCommand { get; }

    public RharnessCommand HideCommand { get; }

    public RharnessCommand PinCommand { get; }

    public RharnessCommand UnpinCommand { get; }

    private void OnSubtitleChanged(object? sender, PropertyChangedEventArgs e) => Subtitle = (Content as IPanelSubtitle)?.Subtitle;

    private static Task Set(Action action)
    {
        action();
        return Task.CompletedTask;
    }
}
