using Rharness.Client;

namespace Rharness.Presentation.Session;

/// <summary>Дифф до коммита панели «Git»: клик по Changes (индекс ↔ рабочая копия) или Staged (HEAD ↔ индекс) → <c>git/diff</c>.</summary>
public sealed partial class GitViewModel
{
    private GitChangeViewModel? _selectedChange;
    private GitDiffViewModel? _diff;
    private bool _diffIsStaged;
    private string _diffError = string.Empty;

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

    public string DiffError
    {
        get => _diffError;
        private set => Set(ref _diffError, value);
    }

    /// <summary>Контекст открытого диффа: «HEAD ↔ индекс» (Staged) или «индекс ↔ рабочая копия» (Changes) — как в VS Code.</summary>
    public string DiffContext => DiffIsStaged ? "HEAD ↔ индекс" : "индекс ↔ рабочая копия";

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
}
