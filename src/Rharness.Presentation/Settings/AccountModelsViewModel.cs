using System.Collections.ObjectModel;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Список моделей аккаунта: всё от провайдера + видимый ряд (известные первыми; без «показать все» — только известные;
/// поиск — по всему списку). Выбранная модель — база харнеса (features 4.6). Загрузка и ошибки — в тексте статуса.
/// </summary>
public sealed class AccountModelsViewModel : ViewModelBase
{
    private IReadOnlyList<ModelItemViewModel> _all = [];
    private string _search = string.Empty;
    private bool _showAll;
    private bool _isLoading;
    private string? _statusText;
    private string? _selectedId;

    public ObservableCollection<ModelItemViewModel> Visible { get; } = [];

    /// <summary>Поиск по id и имени, без регистра.</summary>
    public string Search
    {
        get => _search;
        set
        {
            if (Set(ref _search, value))
            {
                Refilter();
            }
        }
    }

    /// <summary>Переключатель «показать все»: известные модели первыми, остальные ниже.</summary>
    public bool ShowAll
    {
        get => _showAll;
        set
        {
            if (Set(ref _showAll, value))
            {
                Refilter();
            }
        }
    }

    public bool IsLoading
    {
        get => _isLoading;
        internal set => Set(ref _isLoading, value);
    }

    /// <summary>«Модели (12) · от провайдера · 14:05» · «модели от провайдера, кэш» · текст ошибки.</summary>
    public string? StatusText
    {
        get => _statusText;
        internal set => Set(ref _statusText, value);
    }

    /// <summary>Id модели, выбранной базой харнеса (отмечается в списке).</summary>
    public string? SelectedId
    {
        get => _selectedId;
        internal set
        {
            if (Set(ref _selectedId, value))
            {
                MarkSelected();
            }
        }
    }

    public bool HasModels => _all.Count > 0;

    /// <summary>Все модели провайдера без фильтра — селект модели в «Базе по умолчанию» (R0.8d).</summary>
    public IReadOnlyList<ModelItemViewModel> All => _all;

    /// <summary>«показать все (N)» / «только известные»: переключатель блока моделей в карточке.</summary>
    public RharnessCommand ToggleShowAllCommand { get; }

    public AccountModelsViewModel()
    {
        ToggleShowAllCommand = new RharnessCommand(() =>
        {
            ShowAll = !ShowAll;
            return Task.CompletedTask;
        });
    }

    /// <summary>Сколько скрыто за «показать все» (без поиска).</summary>
    public int HiddenCount => _all.Count(model => !model.IsKnown);

    public bool HasHidden => HiddenCount > 0;

    /// <summary>Подпись переключателя: «показать все (3)» · «только известные».</summary>
    public string ShowAllText => ShowAll ? "только известные" : HiddenCount > 0 ? $"показать все ({HiddenCount})" : "показать все";

    /// <summary>Список от супервизора: сортировка его, «известность» — наша.</summary>
    internal void Apply(AccountsModelsResult result, IReadOnlyList<string> knownPrefixes)
    {
        _all = result.Models
            .Select(model => new ModelItemViewModel(model.Id, model.DisplayName, KnownModels.IsKnown(model.Id, knownPrefixes)))
            .ToArray();
        StatusText = $"Модели ({_all.Count}) · от провайдера · {result.FetchedAt.ToLocalTime():HH:mm}" + (result.FromCache ? " · кэш" : string.Empty);
        Refilter();
        RaiseChanged(nameof(HasModels), nameof(HiddenCount), nameof(HasHidden), nameof(ShowAllText));
        MarkSelected();
    }

    internal void Fail(Exception error) => StatusText = "Модели не получены: " + ErrorText.Describe(error);

    internal void Reset()
    {
        _all = [];
        StatusText = null;
        Refilter();
        RaiseChanged(nameof(HasModels), nameof(HiddenCount), nameof(HasHidden), nameof(ShowAllText));
    }

    /// <summary>Известные первыми (внутри групп — как отсортировал провайдер), затем поиск; без «показать все» — только известные.</summary>
    private void Refilter()
    {
        var query = _search.Trim();
        IEnumerable<ModelItemViewModel> candidates = _showAll || query.Length > 0 ? _all : _all.Where(model => model.IsKnown);
        if (query.Length > 0)
        {
            candidates = candidates.Where(model => model.Id.Contains(query, StringComparison.OrdinalIgnoreCase)
                || (model.DisplayName?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        var ordered = candidates.OrderBy(model => model.IsKnown ? 0 : 1); // стабильно: внутри групп — порядок провайдера
        Visible.Clear();
        foreach (var model in ordered)
        {
            Visible.Add(model);
        }

        RaiseChanged(nameof(HiddenCount), nameof(HasHidden), nameof(ShowAllText));
    }

    private void MarkSelected()
    {
        foreach (var model in _all)
        {
            model.IsSelected = model.Id == _selectedId;
        }
    }
}
