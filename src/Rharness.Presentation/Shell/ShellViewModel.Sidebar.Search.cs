namespace Rharness.Presentation.Shell;

/// <summary>Поиск по сессиям (features 2.8): фильтр групп и архива по подстроке без учёта регистра — по имени и пути проекта;
/// по живым, закрытым и архивным строкам (R0.5a дал список с историей).</summary>
public sealed partial class ShellViewModel
{
    private void ApplyFilter()
    {
        var query = _searchText.Trim();
        foreach (var group in Projects)
        {
            group.Filter(query);
        }

        foreach (var archived in Archive)
        {
            archived.IsHidden = !archived.Matches(query);
        }

        HasNoResults = query.Length > 0 && !Projects.Any(group => group.IsVisible) && !(IsArchiveVisible && Archive.Any(archived => !archived.IsHidden));
        RaiseChanged(nameof(IsSearching), nameof(ArchiveText));
    }

    /// <summary>Убрать текст поиска (крестик в поле, Esc).</summary>
    public void ClearSearch()
    {
        SearchText = string.Empty;
        IsSearchOpen = false;
    }

    /// <summary>Крестик в поле поиска.</summary>
    public RharnessCommand ClearSearchCommand { get; private set; } = null!;
}
