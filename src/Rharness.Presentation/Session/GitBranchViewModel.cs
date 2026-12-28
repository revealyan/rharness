using Rharness.Protocol;

namespace Rharness.Presentation.Session;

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
