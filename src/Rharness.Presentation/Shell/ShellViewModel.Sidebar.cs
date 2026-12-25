using System.Collections.ObjectModel;

namespace Rharness.Presentation.Shell;

/// <summary>
/// Сайдбар (R0.3): состояние, не связанное с отдельной строкой — табы машин, поиск, архив, свёртка до рейки.
/// Команды — ShellViewModel.Sidebar.Commands, поиск — .Sidebar.Search, проекты — .Sidebar.Projects, архив — .Sidebar.Archive.
/// </summary>
public sealed partial class ShellViewModel
{
    private string _searchText = string.Empty;
    private bool _isSearchOpen;
    private bool _isArchiveVisible;
    private bool _hasNoResults;

    private readonly IFolderPicker _folderPicker;

    /// <summary>Раскладка оболочки (клиентские настройки): свёрнут ли сайдбар; переживает перезапуск.</summary>
    public ShellLayoutSettings Layout { get; }

    /// <summary>Табы машин сверху сайдбара (features 2.1): сейчас одна — локальный супервизор.</summary>
    public MachineTabsViewModel Machines { get; }

    /// <summary>Архивные строки (показаны, только когда включён «Архив (N)»), в порядке списка — последние сверху.</summary>
    public ObservableCollection<SessionListItemViewModel> Archive { get; } = [];

    public int ArchivedCount => Archive.Count;

    /// <summary>Текст поиска: фильтр по имени и пути проекта (подстрока без учёта регистра) по живым, закрытым и архивным.</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (Set(ref _searchText, value))
            {
                ApplyFilter();
            }
        }
    }

    public bool IsSearching => !string.IsNullOrWhiteSpace(_searchText);

    /// <summary>Поле поиска получило запрос на фокус (Ctrl+F / Ctrl+K, кнопка лупы в рейке): view фокусирует и сбрасывает.</summary>
    public bool IsSearchOpen
    {
        get => _isSearchOpen;
        set => Set(ref _isSearchOpen, value);
    }

    /// <summary>«Архив (N)» внизу сайдбара развёрнут — архивные строки показаны притушенными.</summary>
    public bool IsArchiveVisible
    {
        get => _isArchiveVisible;
        set
        {
            if (Set(ref _isArchiveVisible, value))
            {
                ApplyFilter();
            }
        }
    }

    /// <summary>Поиск непустой и ничего не нашёл — «Ничего не нашлось».</summary>
    public bool HasNoResults
    {
        get => _hasNoResults;
        private set => Set(ref _hasNoResults, value);
    }

    /// <summary>Счётчик для строки «Архив (N)».</summary>
    public string ArchiveText => IsArchiveVisible ? $"▾ Архив ({ArchivedCount})" : $"▸ Архив ({ArchivedCount})";

    /// <summary>Живые сессии — точки статуса в рейке, когда сайдбар свёрнут.</summary>
    public IReadOnlyList<SessionListItemViewModel> LiveSessions => [.. _items.Values.Where(item => item.IsLive).OrderByDescending(item => item.LastEventAt ?? item.CreatedAt)];
}
