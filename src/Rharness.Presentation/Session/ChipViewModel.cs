namespace Rharness.Presentation.Session;

/// <summary>Вариант чипа: значение, которое уйдёт в спеку запуска, и его заголовок в UI.</summary>
public sealed record ChipOption<T>(T Value, string Title);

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

/// <summary>Чип с выбором: харнес (из установленных), аккаунт (из найденных), режим прав.</summary>
public sealed class ChoiceChipViewModel<T>(string label, bool isEnabled = true, string? hint = null) : ChipViewModel(label, isEnabled, hint)
{
    private IReadOnlyList<ChipOption<T>> _options = [];
    private ChipOption<T>? _selected;

    public IReadOnlyList<ChipOption<T>> Options
    {
        get => _options;
        private set => Set(ref _options, value);
    }

    public ChipOption<T>? Selected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
            {
                ValueChanged();
            }
        }
    }

    /// <summary>Выбранное значение спеки или default — ничего не выбрано.</summary>
    public T? SelectedValue => Selected is { } selected ? selected.Value : default;

    public override string ValueText => Selected?.Title ?? string.Empty;

    /// <summary>Заполняет варианты и выбирает предпочтительный (нет в списке — первый).</summary>
    public void SetOptions(IReadOnlyList<ChipOption<T>> options, T? preferred)
    {
        Options = options;
        Selected = options.FirstOrDefault(option => preferred is { } value && EqualityComparer<T>.Default.Equals(option.Value, value)) ?? options.FirstOrDefault();
    }
}
