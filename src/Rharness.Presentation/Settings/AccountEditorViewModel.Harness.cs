using Rharness.Presentation.Session;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Выбор харнеса в форме нового аккаунта (features 4.1 «рядом выбор харнеса»; R0.11b — в каталоге Codex): список — каталог,
/// ставит вкладка; только для нового — аккаунт по ключу принадлежит одному харнесу, при правке харнес не меняется.
/// </summary>
public sealed partial class AccountEditorViewModel
{
    /// <summary>
    /// Харнес, для которого аккаунт (features 4.1 «рядом выбор харнеса»; R0.11b — в каталоге Codex): список — каталог, ставит
    /// вкладка (<see cref="SetHarnesses"/>). Только для нового: аккаунт по ключу принадлежит одному харнесу
    /// (<c>AccountInfo.harness</c>), при правке — как у аккаунта.
    /// </summary>
    public IReadOnlyList<ChipOption<string>> HarnessOptions
    {
        get => _harnessOptions;
        private set
        {
            _harnessOptions = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasHarnessChoice));
            OnPropertyChanged(nameof(SelectedHarnessOption));
        }
    }

    /// <summary>Выбор харнеса показан, только когда их в каталоге больше одного и аккаунт новый.</summary>
    public bool HasHarnessChoice => IsNew && HarnessOptions.Count > 1;

    public string SelectedHarness
    {
        get => _selectedHarness;
        set
        {
            if (Set(ref _selectedHarness, value))
            {
                OnPropertyChanged(nameof(SelectedHarnessOption));
            }
        }
    }

    /// <summary>Та же выборка для ComboBox: пункт списка по значению (нет в списке — первый).</summary>
    public ChipOption<string> SelectedHarnessOption
    {
        get => HarnessOptions.FirstOrDefault(option => option.Value == SelectedHarness) ?? HarnessOptions[0];
        set
        {
            if (value is not null)
            {
                SelectedHarness = value.Value;
            }
        }
    }

    internal void SetHarnesses(IReadOnlyList<string> names, string? preferred)
    {
        HarnessOptions = names.Count > 0 ? names.Select(name => new ChipOption<string>(name, HarnessNames.Title(name))).ToArray() : HarnessOptions;
        if (preferred is not null && names.Contains(preferred, StringComparer.OrdinalIgnoreCase))
        {
            SelectedHarness = preferred;
        }
    }
}
