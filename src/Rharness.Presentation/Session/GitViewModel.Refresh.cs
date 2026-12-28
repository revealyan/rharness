using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>Обновление статуса панели «Git»: <c>git/status</c> + <c>git/branches</c> (ветки — селект только просмотр); ошибки репозитория — строкой состояния.</summary>
public sealed partial class GitViewModel
{
    private bool _isLoading;
    private GitBranchViewModel? _currentBranch;

    /// <summary>Текущая ветка в селекте веток (только просмотр); null — отделённый HEAD.</summary>
    public GitBranchViewModel? CurrentBranch
    {
        get => _currentBranch;
        private set => Set(ref _currentBranch, value);
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (Set(ref _isLoading, value))
            {
                RefreshCommand?.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>«Обновить» и открытие панели: статус + ветки (история — отдельно, при открытии).</summary>
    public async Task RefreshAsync()
    {
        if (_client is null || _projectPath() is not { Length: > 0 } path)
        {
            Notice = "Папка проекта не выбрана.";
            return;
        }

        var generation = ++_generation;
        IsLoading = true;
        try
        {
            var status = await _client.Git.StatusAsync(path).ConfigureAwait(false);
            var branches = await _client.Git.BranchesAsync(path).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                if (generation == _generation)
                {
                    ApplyStatus(status);
                    ApplyBranches(branches);
                }
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() =>
            {
                if (generation == _generation)
                {
                    ApplyStatusError(e);
                }
            });
        }
        finally
        {
            _dispatcher.Post(() =>
            {
                if (generation == _generation)
                {
                    IsLoading = false;
                }
            });
        }
    }

    public void ApplyStatus(GitStatusResult status)
    {
        Branch = status.Branch;
        Upstream = status.Upstream;
        Ahead = status.Ahead;
        Behind = status.Behind;
        Replace(Changes, status.Changes.Where(change => !change.Staged).Select(change => new GitChangeViewModel(change)));
        Replace(Staged, status.Changes.Where(change => change.Staged).Select(change => new GitChangeViewModel(change)));
        NotRepository = GitNotFound = false;
        Notice = string.Empty;
        if (SelectedChange is { } selected && !Changes.Concat(Staged).Any(change => change.Path == selected.Path && change.Staged == selected.Staged))
        {
            SelectedChange = null;
            Diff = null; // файл больше не изменён — дифф закрываем
        }

        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(IsClean));
    }

    /// <summary>-32021 — «Это не репозиторий» (притушено), -32020 — «git не найден — установите Git».</summary>
    public void ApplyStatusError(Exception e)
    {
        NotRepository = e is RpcException repo && repo.Is(RpcErrorCode.NotARepository);
        GitNotFound = e is RpcException git && git.Is(RpcErrorCode.GitNotFound);
        Notice = NotRepository ? "Это не репозиторий" : GitNotFound ? "git не найден — установите Git" : ErrorText.Describe(e);
        if (!IsReady)
        {
            Changes.Clear();
            Staged.Clear();
            Branch = string.Empty;
            Upstream = null;
        }

        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(IsClean));
    }

    public void ApplyBranches(GitBranchesResult branches)
    {
        Replace(Branches, branches.Branches.Select(branch => new GitBranchViewModel(branch, branches.Detached)));
        CurrentBranch = Branches.FirstOrDefault(branch => branch.Current);
    }
}
