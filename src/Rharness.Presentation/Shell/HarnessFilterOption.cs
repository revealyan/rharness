using Rharness.Presentation.Session;

namespace Rharness.Presentation.Shell;

/// <summary>Сегмент фильтра сайдбара по харнесу (R0.11b): «Все» (<see cref="Harness"/> null) или «Claude Code» / «Codex».</summary>
public sealed class HarnessFilterOption(string? harness) : ViewModelBase
{
    private bool _isSelected;

    public string? Harness { get; } = harness;

    public string Title { get; } = harness is null ? ShellViewModel.AllHarnesses : HarnessNames.Title(harness);

    public bool IsSelected
    {
        get => _isSelected;
        internal set => Set(ref _isSelected, value);
    }
}
