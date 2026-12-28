using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>Статус рабочей копии панели «Git»: ветка, upstream, ahead/behind, Changes/Staged, ошибки репозитория.</summary>
public sealed partial class GitViewModel
{
    private string _branch = string.Empty;
    private string? _upstream;
    private int _ahead;
    private int _behind;
    private string _notice = string.Empty;
    private bool _notRepository;
    private bool _gitNotFound;
    private bool _isLoading;
    private GitChangeViewModel? _selectedChange;
    private GitDiffViewModel? _diff;
    private bool _diffIsStaged;
    private string _diffError = string.Empty;
    private string _historyError = string.Empty;

    /// <summary>Ветка (<c>HEAD</c> при отделённом HEAD).</summary>
    public string Branch
    {
        get => _branch;
        private set
        {
            if (Set(ref _branch, value))
            {
                OnPropertyChanged(nameof(IsReady));
            }
        }
    }

    public string? Upstream
    {
        get => _upstream;
        private set
        {
            if (Set(ref _upstream, value))
            {
                OnPropertyChanged(nameof(HasUpstream));
                OnPropertyChanged(nameof(UpstreamShort));
            }
        }
    }

    /// <summary>Upstream задан — показываем его имя.</summary>
    public bool HasUpstream => Upstream is not null;

    public int Ahead
    {
        get => _ahead;
        private set
        {
            if (Set(ref _ahead, value))
            {
                OnPropertyChanged(nameof(DivergenceText));
            }
        }
    }

    public int Behind
    {
        get => _behind;
        private set
        {
            if (Set(ref _behind, value))
            {
                OnPropertyChanged(nameof(DivergenceText));
            }
        }
    }

    /// <summary>«↑1 ↓2» относительно upstream (по последнему fetch); пусто — в синкроне или upstream нет.</summary>
    public string DivergenceText => Ahead == 0 && Behind == 0 ? string.Empty : $"↑{Ahead} ↓{Behind}";

    /// <summary>«origin/main» без префикса <c>origin/</c> — короче в шапке; пусто — upstream нет.</summary>
    public string UpstreamShort => Upstream is null ? string.Empty : Upstream.Contains('/') ? Upstream[(Upstream.IndexOf('/') + 1)..] : Upstream;

    /// <summary>«Это не репозиторий» · «git не найден — установите Git» · текст прочей ошибки · «Папка проекта не выбрана».</summary>
    public string Notice
    {
        get => _notice;
        private set => Set(ref _notice, value);
    }

    /// <summary>Папка не в репозитории (-32021): панель притушена, списки пустые.</summary>
    public bool NotRepository
    {
        get => _notRepository;
        private set
        {
            if (Set(ref _notRepository, value))
            {
                OnPropertyChanged(nameof(IsReady));
            }
        }
    }

    /// <summary>git не найден (-32020): «установите Git».</summary>
    public bool GitNotFound
    {
        get => _gitNotFound;
        private set
        {
            if (Set(ref _gitNotFound, value))
            {
                OnPropertyChanged(nameof(IsReady));
            }
        }
    }

    /// <summary>Репозиторий найден и git есть: статус прочитан (есть ветка), без ошибок «не репозиторий»/«git не найден».</summary>
    public bool IsReady => Branch.Length > 0 && !NotRepository && !GitNotFound;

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

    public string DiffError
    {
        get => _diffError;
        private set => Set(ref _diffError, value);
    }

    public string HistoryError
    {
        get => _historyError;
        private set => Set(ref _historyError, value);
    }

    public GitChangeViewModel? SelectedChange
    {
        get => _selectedChange;
        private set => Set(ref _selectedChange, value);
    }

    /// <summary>Дифф открытого файла Changes/Staged; null — закрыт.</summary>
    public GitDiffViewModel? Diff
    {
        get => _diff;
        private set => Set(ref _diff, value);
    }

    /// <summary>Дифф из Staged (HEAD↔индекс), не из Changes (индекс↔рабочая копия).</summary>
    public bool DiffIsStaged
    {
        get => _diffIsStaged;
        private set => Set(ref _diffIsStaged, value);
    }

    /// <summary>Ни Changes, ни Staged — «Чисто».</summary>
    public bool IsClean => Changes.Count == 0 && Staged.Count == 0;

    /// <summary>Контекст открытого диффа: «HEAD ↔ индекс» (Staged) или «индекс ↔ рабочая копия» (Changes) — как в VS Code.</summary>
    public string DiffContext => DiffIsStaged ? "HEAD ↔ индекс" : "индекс ↔ рабочая копия";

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

    /// <summary>Изменения служебных файлов, по которым статус устарел: индекс, HEAD, ссылки.</summary>
    private static bool IsGitInternal(string path) =>
        path.StartsWith(".git/index", StringComparison.Ordinal) || path.StartsWith(".git/HEAD", StringComparison.Ordinal) || path.StartsWith(".git/refs", StringComparison.Ordinal);
}
