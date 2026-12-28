using System.Collections.ObjectModel;
using Rharness.Client;

namespace Rharness.Presentation.Session;

/// <summary>
/// Панель «Git» (features 3.6, R0.7b): ветка и ahead/behind, Changes и Staged (клик — дифф до коммита), история
/// страницами («ещё»; клик по коммиту — <c>git/show</c>), ветки — только просмотр. Всё чтение: stage/commit/checkout
/// не в этом релизе. Пока панель показана — обновляется по <c>files/changed</c> с путями <c>.git/…</c> (слежение держит
/// панель «Файлы»; без неё — кнопка «Обновить»). Ошибки: -32021 — «Это не репозиторий» (притушено), -32020 — «git не найден».
/// Файлы: тело (жизненный цикл) · .Status (статус, свойства, изменения) · .History (дифф, лог, ветки).
/// </summary>
public sealed partial class GitViewModel : ViewModelBase, IPanelActivation, IPanelSubtitle
{
    private readonly SupervisorClient? _client;
    private readonly IUiDispatcher _dispatcher;
    private readonly Func<string?> _projectPath;
    private bool _active;
    private int _generation;

    public GitViewModel(SupervisorClient? client, IUiDispatcher dispatcher, Func<string?> projectPath)
    {
        _client = client;
        _dispatcher = dispatcher;
        _projectPath = projectPath;
        RefreshCommand = new RharnessCommand(() => RefreshAsync(), () => !IsLoading, dispatcher);
        OpenChangeCommand = new ParameterCommand<GitChangeViewModel>(change => _ = OpenChangeAsync(change));
        OpenCommitCommand = new ParameterCommand<GitCommitViewModel>(commit => _ = OpenCommitAsync(commit));
        MoreCommitsCommand = new RharnessCommand(LoadMoreAsync, () => HasMoreCommits && !IsLoadingMore, dispatcher); // «ещё» — без параметра
        CloseDiffCommand = new RharnessCommand(() =>
        {
            Diff = null;
            SelectedChange = null; // закрыть дифф — снять и подсветку строки
            return Task.CompletedTask;
        }, dispatcher: dispatcher);
        if (client is null)
        {
            return; // view-model без канала (тесты)
        }

        // статус устарел: индекс/HEAD/refs поменялись (слежение — от панели «Файлы», если она открыта)
        client.Files.Changed += notification =>
        {
            if (_active && notification.ProjectPath == _projectPath() && notification.Paths.Any(IsGitInternal))
            {
                _dispatcher.Post(() => _ = RefreshAsync());
            }
        };
    }

    /// <summary>Не в индексе (рабочая копия ↔ индекс).</summary>
    public ObservableCollection<GitChangeViewModel> Changes { get; } = [];

    /// <summary>В индексе (HEAD ↔ индекс).</summary>
    public ObservableCollection<GitChangeViewModel> Staged { get; } = [];

    /// <summary>История текущей ветки, новые сверху; страницы по 50.</summary>
    public ObservableCollection<GitCommitViewModel> Commits { get; } = [];

    public ObservableCollection<GitBranchViewModel> Branches { get; } = [];

    public RharnessCommand RefreshCommand { get; }

    public ParameterCommand<GitChangeViewModel> OpenChangeCommand { get; }

    public ParameterCommand<GitCommitViewModel> OpenCommitCommand { get; }

    /// <summary>«ещё» — следующая страница истории (доступна, пока есть <c>nextCursor</c>).</summary>
    public RharnessCommand MoreCommitsCommand { get; }

    /// <summary>«✕» диффа: закрыть блок и снять выбор строки.</summary>
    public RharnessCommand CloseDiffCommand { get; }

    /// <summary>Шапка панели: «main · 3 изменения»; без репозитория — пусто.</summary>
    public string? Subtitle => !IsReady ? null : Branch + (Changes.Count + Staged.Count == 0 ? string.Empty : $" · {Formatting.Count(Changes.Count + Staged.Count, "изменение", "изменения", "изменений")}");

    /// <summary>Панель показана — статус, ветки и первая страница истории.</summary>
    public void Activate()
    {
        if (_active)
        {
            return;
        }

        _active = true;
        _ = RefreshAsync();
        _ = LoadHistoryAsync();
    }

    public void Deactivate()
    {
        _active = false;
        _generation++;
    }

    /// <summary>Проект сессии сменился — всё заново.</summary>
    public void Rebind()
    {
        Reset();
        if (_active)
        {
            Deactivate();
            Activate();
        }
    }

    /// <summary>Новый проект (чистый контекст) — пусто.</summary>
    public void Reset()
    {
        Changes.Clear();
        Staged.Clear();
        Commits.Clear();
        Branches.Clear();
        Diff = null;
        SelectedChange = null;
        Branch = string.Empty;
        Upstream = null;
        Ahead = Behind = 0;
        Notice = string.Empty;
        NotRepository = GitNotFound = false;
        DiffError = HistoryError = string.Empty;
        _nextCursor = null;
        OnPropertyChanged(nameof(Subtitle));
        MoreCommitsCommand?.RaiseCanExecuteChanged();
    }

    private static void Replace<T>(ObservableCollection<T> collection, IEnumerable<T> items)
    {
        collection.Clear();
        foreach (var item in items)
        {
            collection.Add(item);
        }
    }
}
