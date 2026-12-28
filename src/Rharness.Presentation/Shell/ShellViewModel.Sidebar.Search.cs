namespace Rharness.Presentation.Shell;

/// <summary>Поиск по сессиям (features 2.8) и фильтр по харнесу (R0.11b): группы, архив и пустые группы — по подстроке без учёта
/// регистра (имя, путь проекта) и выбранному харнесу; по живым, закрытым и архивным строкам (R0.5a дал список с историей).</summary>
public sealed partial class ShellViewModel
{
    private void ApplyFilter()
    {
        RebuildHarnessFilters();
        var query = _searchText.Trim();
        var harness = HarnessFilterValue;
        foreach (var group in Projects)
        {
            group.Filter(query, harness);
        }

        foreach (var archived in Archive)
        {
            archived.IsHidden = !archived.Matches(query, harness);
        }

        var filtered = query.Length > 0 || harness is not null;
        HasNoResults = filtered && !Projects.Any(group => group.IsVisible) && !(IsArchiveVisible && Archive.Any(archived => !archived.IsHidden));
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
