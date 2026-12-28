using System.Collections.ObjectModel;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>История панели «Git»: дифф файла по клику (до коммита), лог страницами, тело коммита (<c>git/show</c>), ветки.</summary>
public sealed partial class GitViewModel
{
    private const int PageSize = 50;
    private string? _nextCursor;
    private bool _isLoadingMore;

    /// <summary>Есть ещё страницы истории (<c>nextCursor</c>) — кнопка «ещё».</summary>
    public bool HasMoreCommits => _nextCursor is not null;

    public bool IsLoadingMore
    {
        get => _isLoadingMore;
        private set => Set(ref _isLoadingMore, value);
    }

    /// <summary>Клик по Changes — индекс↔рабочая копия, по Staged — HEAD↔индекс (как в VS Code).</summary>
    public async Task OpenChangeAsync(GitChangeViewModel change)
    {
        if (_client is null || _projectPath() is not { Length: > 0 } path)
        {
            return;
        }

        SelectedChange = change;
        Diff = null;
        DiffError = string.Empty;
        DiffIsStaged = change.Staged;
        OnPropertyChanged(nameof(DiffContext));
        try
        {
            var diff = await _client.Git.DiffAsync(path, change.Path, change.Staged).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                if (ReferenceEquals(SelectedChange, change))
                {
                    Diff = new GitDiffViewModel(diff);
                }
            });
        }
        catch (Exception e)
        {
            var message = ErrorText.Describe(e);
            _dispatcher.Post(() =>
            {
                if (ReferenceEquals(SelectedChange, change))
                {
                    DiffError = message;
                }
            });
        }
    }

    /// <summary>Первая страница истории — при открытии панели и «Обновить».</summary>
    public async Task LoadHistoryAsync()
    {
        if (_client is null || _projectPath() is not { Length: > 0 } path)
        {
            return;
        }

        var generation = _generation;
        HistoryError = string.Empty;
        try
        {
            var page = await _client.Git.LogAsync(path, PageSize).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                if (generation == _generation)
                {
                    ApplyLog(page, clear: true);
                }
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() =>
            {
                if (generation == _generation && e is RpcException rpc && (rpc.Is(RpcErrorCode.NotARepository) || rpc.Is(RpcErrorCode.GitNotFound)))
                {
                    ApplyStatusError(e); // панель открылась сразу в историю — ту же ошибку объясняем в шапке
                }
                else if (generation == _generation)
                {
                    HistoryError = ErrorText.Describe(e);
                }
            });
        }
    }

    /// <summary>«ещё» — следующая страница от <c>nextCursor</c>.</summary>
    public async Task LoadMoreAsync()
    {
        if (_client is null || _projectPath() is not { Length: > 0 } path || _nextCursor is not { } cursor || IsLoadingMore)
        {
            return;
        }

        IsLoadingMore = true;
        var generation = _generation;
        try
        {
            var page = await _client.Git.LogAsync(path, PageSize, null, cursor).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                if (generation == _generation)
                {
                    ApplyLog(page, clear: false);
                }
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() =>
            {
                if (generation == _generation)
                {
                    HistoryError = ErrorText.Describe(e);
                }
            });
        }
        finally
        {
            _dispatcher.Post(() =>
            {
                if (generation == _generation)
                {
                    IsLoadingMore = false;
                }
            });
        }
    }

    public void ApplyLog(GitLogResult page, bool clear)
    {
        if (clear)
        {
            Commits.Clear();
        }

        var known = Commits.Select(commit => commit.Hash).ToHashSet(StringComparer.Ordinal);
        foreach (var commit in page.Commits.Where(commit => !known.Contains(commit.Hash)))
        {
            Commits.Add(new GitCommitViewModel(commit));
        }

        _nextCursor = page.NextCursor;
        OnPropertyChanged(nameof(HasMoreCommits));
        MoreCommitsCommand.RaiseCanExecuteChanged(); // «ещё» доступна, пока есть следующая страница
    }

    /// <summary>Клик по коммиту — раскрыть тело (<c>git/show</c>); повторный клик — свернуть.</summary>
    public async Task OpenCommitAsync(GitCommitViewModel commit)
    {
        if (commit.IsExpanded)
        {
            commit.IsExpanded = false;
            return;
        }

        commit.IsExpanded = true;
        if (commit.Detail is not null || _client is null || _projectPath() is not { Length: > 0 } path)
        {
            return;
        }

        try
        {
            var show = await _client.Git.ShowAsync(path, commit.Hash).ConfigureAwait(false);
            _dispatcher.Post(() => commit.Detail = new GitCommitDetailViewModel(show));
        }
        catch (Exception e)
        {
            var message = ErrorText.Describe(e);
            _dispatcher.Post(() =>
            {
                commit.IsExpanded = false;
                HistoryError = message;
            });
        }
    }

    /// <summary>Текущая ветка в селекте веток (только просмотр); null — отделённый HEAD.</summary>
    public GitBranchViewModel? CurrentBranch
    {
        get => _currentBranch;
        private set => Set(ref _currentBranch, value);
    }

    private GitBranchViewModel? _currentBranch;

    public void ApplyBranches(GitBranchesResult branches)
    {
        Replace(Branches, branches.Branches.Select(branch => new GitBranchViewModel(branch, branches.Detached)));
        CurrentBranch = Branches.FirstOrDefault(branch => branch.Current);
    }
}

/// <summary>Ветка в селекте панели «Git»: имя, текущая ли, upstream и расхождение. Только просмотр (checkout — позже).</summary>
public sealed class GitBranchViewModel : ViewModelBase
{
    public GitBranchViewModel(BranchInfo branch, bool detached)
    {
        Name = branch.Name;
        Upstream = branch.Upstream;
        Ahead = branch.Ahead;
        Behind = branch.Behind;
        Current = branch.Current && !detached;
        LastCommitAt = branch.LastCommitAt;
        Subject = branch.Subject;
    }

    public string Name { get; }

    public string? Upstream { get; }

    public int? Ahead { get; }

    public int? Behind { get; }

    public bool Current { get; }

    public DateTime? LastCommitAt { get; }

    public string? Subject { get; }

    /// <summary>«↑1 ↓2» при живом upstream; пусто — в синкроне или upstream нет.</summary>
    public string DivergenceText => Ahead is { } a && Behind is { } b && (a != 0 || b != 0) ? $"↑{a} ↓{b}" : string.Empty;

    public string Display => Name + (Current ? " •" : string.Empty);
}
