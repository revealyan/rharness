namespace Rharness.Presentation.Session;

/// <summary>
/// Чип с выбором — не-дженерик поверхность для view и контрола: варианты строками (<see cref="Options"/>: значение →
/// заголовок), выбранное значение строкой (<see cref="SelectedValue"/>; установка выбирает вариант с таким значением) и
/// событие <see cref="SelectionChanged"/>. Типизированное значение — у наследника <see cref="ChoiceChipViewModel{T}"/>;
/// в XAML DataType для дженерика не написать, поэтому адаптер работает с этим классом без switch по типу.
/// </summary>
public abstract class ChoiceChipViewModel : ChipViewModel
{
    protected ChoiceChipViewModel(string label, bool isEnabled, string? hint) : base(label, isEnabled, hint)
    {
    }

    /// <summary>Варианты: значение строкой (как в спеке) и заголовок в списке.</summary>
    public abstract IReadOnlyList<ChipOption> Options { get; }

    /// <summary>Значение выбранного варианта строкой; null — ничего не выбрано. Установка — вариант с таким значением; нет такого — ничего.</summary>
    public abstract string? SelectedValue { get; set; }

    /// <summary>Выбор изменился — человеком или <c>SetOptions</c>.</summary>
    public event Action<ChoiceChipViewModel>? SelectionChanged;

    /// <summary>Клик по серому варианту (<see cref="ChipOption.IsEnabled"/> false): не выбирается, а просит действия — установки
    /// харнеса (R0.11b). Параметр — вариант, на который нажали.</summary>
    public event Action<ChoiceChipViewModel, ChipOption>? OptionActivated;

    /// <summary>Нажатие на вариант в списке: серый — <see cref="OptionActivated"/>, обычный — выбор.</summary>
    public void ActivateOption(ChipOption option)
    {
        if (option.IsEnabled)
        {
            SelectedValue = option.Value;
        }
        else
        {
            OptionActivated?.Invoke(this, option);
        }
    }

    protected void RaiseSelectionChanged() => SelectionChanged?.Invoke(this);
}
