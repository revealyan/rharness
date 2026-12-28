using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>История панели «Git»: <c>git/log</c> страницами по 50 («ещё»), тело коммита по клику (<c>git/show</c>), ветки (<c>git/branches</c>).</summary>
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

    /// <summary>Первая страница истории — при открытии панели.</summary>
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
            var message = ErrorText.Describe(e);
            _dispatcher.Post(() =>
            {
                if (generation == _generation)
                {
                    HistoryError = message;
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

}
