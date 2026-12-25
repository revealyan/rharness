using System.Collections.ObjectModel;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>Модель провайдера в списке аккаунта (features 4.3, 4.4): id уходит в <c>session/start.model</c>; имя — если дал провайдер.</summary>
public sealed class ModelItemViewModel(string id, string? displayName, bool isKnown) : ViewModelBase
{
    private bool _isSelected;

    public string Id { get; } = id;

    public string? DisplayName { get; } = displayName;

    /// <summary>Известная модель провайдера (claude-* у Anthropic, glm-* у Z.ai…) — показывается без «показать все».</summary>
    public bool IsKnown { get; } = isKnown;

    public string Title => DisplayName is { Length: > 0 } name ? name : Id;

    /// <summary>Выбрана как база харнеса.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        internal set => Set(ref _isSelected, value);
    }
}

/// <summary>
/// Какие модели провайдера считаем «известными» (features 4.4 «другие модели»): по умолчанию список показывает их,
/// «показать все» открывает остальные ниже. ? решение дочки: префиксы — по провайдеру, у Anthropic — claude-*;
/// native-аккаунту харнеса Claude оставляем claude-*. Поиск идёт по всему списку.
/// </summary>
public static class KnownModels
{
    public static IReadOnlyList<string> For(AccountProvider? provider) => provider switch
    {
        AccountProvider.Zai => ["glm-"],
        AccountProvider.Openai => ["gpt-", "o1", "o3", "o4", "chatgpt-"],
        _ => ["claude-"],
    };

    public static bool IsKnown(string id, IReadOnlyList<string> prefixes) =>
        prefixes.Any(prefix => id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
}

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

    /// <summary>Сколько скрыто за «показать все» (без поиска).</summary>
    public int HiddenCount => _all.Count(model => !model.IsKnown);

    public bool HasHidden => HiddenCount > 0;

    /// <summary>Список от супервизора: сортировка его, «известность» — наша.</summary>
    internal void Apply(AccountsModelsResult result, IReadOnlyList<string> knownPrefixes)
    {
        _all = result.Models
            .Select(model => new ModelItemViewModel(model.Id, model.DisplayName, KnownModels.IsKnown(model.Id, knownPrefixes)))
            .ToArray();
        StatusText = $"Модели ({_all.Count}) · от провайдера · {result.FetchedAt.ToLocalTime():HH:mm}" + (result.FromCache ? " · кэш" : string.Empty);
        Refilter();
        RaiseChanged(nameof(HasModels), nameof(HiddenCount), nameof(HasHidden));
        MarkSelected();
    }

    internal void Fail(Exception error) => StatusText = "Модели не получены: " + ErrorText.Describe(error);

    internal void Reset()
    {
        _all = [];
        StatusText = null;
        Refilter();
        RaiseChanged(nameof(HasModels), nameof(HiddenCount), nameof(HasHidden));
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

        RaiseChanged(nameof(HiddenCount), nameof(HasHidden));
    }

    private void MarkSelected()
    {
        foreach (var model in _all)
        {
            model.IsSelected = model.Id == _selectedId;
        }
    }
}
