namespace Rharness.Presentation.Session;

/// <summary>Вариант чипа с типизированным значением: значение, которое уйдёт в спеку запуска, и его заголовок в UI.
/// <paramref name="IsEnabled"/> false — вариант показан серым и не выбирается (харнес не установлен), <paramref name="Note"/> —
/// подпись под заголовком («не установлен → Установить», R0.11b); клик по нему — <see cref="ChoiceChipViewModel.OptionActivated"/>.</summary>
public sealed record ChipOption<T>(T Value, string Title, bool IsEnabled = true, string? Note = null);

/// <summary>Вариант чипа строкой — не-дженерик поверхность для контрола и view: значение (как в спеке), заголовок, серый ли, подпись.</summary>
public sealed record ChipOption(string Value, string Title, bool IsEnabled = true, string? Note = null);

/// <summary>
/// Чип композера — одно поле спеки запуска (features 10.1): харнес · аккаунт · проект · ветка/worktree · права · модель · усилие.
/// <see cref="IsEnabled"/> false — чип показан, но менять нельзя (в сборке 1 — ветка/worktree и усилие: в протоколе полей нет),
/// причина — в <see cref="Hint"/>.
/// </summary>
public abstract class ChipViewModel : ViewModelBase
{
    private bool _isEnabled;

    protected ChipViewModel(string label, bool isEnabled, string? hint)
    {
        Label = label;
        _isEnabled = isEnabled;
        Hint = hint;
    }

    public string Label { get; }

    public bool IsEnabled
    {
        get => _isEnabled;
        set => Set(ref _isEnabled, value);
    }

    public string? Hint { get; }

    /// <summary>Значение строкой; пусто — не выбрано.</summary>
    public abstract string ValueText { get; }

    /// <summary>«Аккаунт: claude:oauth» или только «Аккаунт», пока пусто.</summary>
    public string DisplayText => string.IsNullOrEmpty(ValueText) ? Label : $"{Label}: {ValueText}";

    protected void ValueChanged() => RaiseChanged(nameof(ValueText), nameof(DisplayText));
}

/// <summary>Чип со свободным текстом: проект (путь), модель.</summary>
public sealed class TextChipViewModel(string label, string value = "", bool isEnabled = true, string? hint = null) : ChipViewModel(label, isEnabled, hint)
{
    private string _value = value;

    public string Value
    {
        get => _value;
        set
        {
            if (Set(ref _value, value))
            {
                ValueChanged();
            }
        }
    }

    public override string ValueText => Value;
}

/// <summary>Чип с выбором и типизированным значением: харнес (string), аккаунт (string), режим прав (PermissionMode).</summary>
public sealed class ChoiceChipViewModel<T>(string label, bool isEnabled = true, string? hint = null) : ChoiceChipViewModel(label, isEnabled, hint)
{
    private IReadOnlyList<ChipOption<T>> _typed = [];
    private IReadOnlyList<ChipOption> _options = [];
    private ChipOption<T>? _selected;

    /// <summary>Варианты с типизированным значением.</summary>
    public IReadOnlyList<ChipOption<T>> TypedOptions
    {
        get => _typed;
        private set
        {
            _typed = value;
            _options = value.Select(option => new ChipOption(Text(option.Value) ?? string.Empty, option.Title, option.IsEnabled, option.Note)).ToArray();
            OnPropertyChanged();
            OnPropertyChanged(nameof(Options));
        }
    }

    public sealed override IReadOnlyList<ChipOption> Options => _options;

    public ChipOption<T>? Selected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
            {
                ValueChanged();
                RaiseSelectionChanged();
            }
        }
    }

    public sealed override string? SelectedValue
    {
        get => Selected is { } selected ? Text(selected.Value) : null;
        set
        {
            var match = TypedOptions.FirstOrDefault(option => string.Equals(Text(option.Value), value, StringComparison.Ordinal));
            if (match is not null || value is null) // null — сброс; незнакомое значение — ничего не меняется
            {
                Selected = match;
            }
        }
    }

    public override string ValueText => Selected?.Title ?? string.Empty;

    /// <summary>Заполняет варианты и выбирает предпочтительный (нет в списке — первый; серые не выбираются, если есть обычные).</summary>
    public void SetOptions(IReadOnlyList<ChipOption<T>> options, T? preferred)
    {
        TypedOptions = options;
        Selected = options.FirstOrDefault(option => preferred is { } value && EqualityComparer<T>.Default.Equals(option.Value, value))
            ?? options.FirstOrDefault(option => option.IsEnabled)
            ?? options.FirstOrDefault();
    }

    private static string? Text(T? value) => value?.ToString();
}
