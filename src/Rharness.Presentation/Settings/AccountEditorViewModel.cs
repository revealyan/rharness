using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Форма аккаунта (features 4.1, 4.9, 4.13): новый аккаунт по ключу или правка существующего (имя, base URL, замена ключа).
/// Новый требует ключ; при правке пустое поле ключа — не менять. <see cref="SaveCommand"/> вызывает сохранение вкладки
/// (accounts/create или update), ошибка канала — текстом в <see cref="Error"/>, форма остаётся открытой.
/// </summary>
public sealed class AccountEditorViewModel : ViewModelBase
{
    private readonly Func<AccountEditorViewModel, Task> _save;
    private readonly Action _cancel;
    private string _name;
    private AccountProvider _selectedProvider;
    private string _baseUrl;
    private string _apiKey;
    private string? _error;
    private bool _isBaseUrlVisible;
    private string _selectedHarness = "claude";
    private IReadOnlyList<ChipOption<string>> _harnessOptions = [new("claude", HarnessNames.Title("claude"))];

    public AccountEditorViewModel(AccountItemViewModel? existing, Func<AccountEditorViewModel, Task> save, Action cancel, IUiDispatcher dispatcher)
    {
        _save = save;
        _cancel = cancel;
        IsNew = existing is null;
        ExistingId = existing?.Id;
        _name = existing?.Name ?? string.Empty;
        _selectedProvider = existing?.Provider ?? AccountProvider.Anthropic;
        if (existing is not null)
        {
            _selectedHarness = existing.Harness; // при правке харнес не меняется
        }
        _baseUrl = existing?.BaseUrl ?? string.Empty;
        _apiKey = string.Empty;
        _isBaseUrlVisible = existing?.BaseUrl is not null; // свой адрес уже задан — поле открыто сразу
        SaveCommand = new RharnessCommand(() => save(this), () => CanSave, dispatcher);
        ToggleBaseUrlCommand = new RharnessCommand(() =>
        {
            IsBaseUrlVisible = !IsBaseUrlVisible;
            if (!IsBaseUrlVisible)
            {
                BaseUrl = string.Empty; // «стандартный адрес»: пустая строка — сброс для accounts/update
            }

            return Task.CompletedTask;
        }, dispatcher: dispatcher);
        CancelCommand = new RharnessCommand(() =>
        {
            cancel();
            return Task.CompletedTask;
        }, dispatcher: dispatcher);
    }

    /// <summary>Провайдеры на старте (ответ владельца 9): заголовки — как в карточке.</summary>
    public static IReadOnlyList<ChipOption<AccountProvider>> Providers { get; } =
    [
        new(AccountProvider.Anthropic, AccountItemViewModel.TitleOf(AccountProvider.Anthropic)),
        new(AccountProvider.Zai, AccountItemViewModel.TitleOf(AccountProvider.Zai)),
        new(AccountProvider.Openai, AccountItemViewModel.TitleOf(AccountProvider.Openai)),
    ];

    public bool IsNew { get; }

    public string? ExistingId { get; }

    public string Title => IsNew ? "Новый аккаунт" : "Аккаунт «" + Name + "»";

    public string Name
    {
        get => _name;
        set
        {
            if (Set(ref _name, value))
            {
                OnPropertyChanged(nameof(CanSave));
                SaveCommand?.RaiseCanExecuteChanged(); // кнопка «Сохранить» слушает CanExecuteChanged, не PropertyChanged
                if (!IsNew)
                {
                    OnPropertyChanged(nameof(Title));
                }
            }
        }
    }

    public AccountProvider SelectedProvider
    {
        get => _selectedProvider;
        set
        {
            if (Set(ref _selectedProvider, value))
            {
                OnPropertyChanged(nameof(SelectedProviderOption));
            }
        }
    }

    /// <summary>Та же выборка для ComboBox: пункт списка по значению.</summary>
    public ChipOption<AccountProvider> SelectedProviderOption
    {
        get => Providers.First(option => option.Value == SelectedProvider);
        set
        {
            if (value is not null) // сброс выделения из UI (null) провайдера не трогает
            {
                SelectedProvider = value.Value;
            }
        }
    }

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

    /// <summary>Ключ — PasswordBox (секрет), в view-model попадает строкой; подсказка при правке: пусто — не менять.</summary>
    public string ApiKeyHint => IsNew ? "ключ провайдера — хранится у супервизора, в канале только при сохранении" : "оставьте пустым, чтобы не менять ключ";

    /// <summary>Свой base URL спрятан за «изменить адрес»: большинству нужен стандартный (features 4.2).</summary>
    public bool IsBaseUrlVisible
    {
        get => _isBaseUrlVisible;
        private set => Set(ref _isBaseUrlVisible, value);
    }

    public string ToggleBaseUrlText => IsBaseUrlVisible ? "стандартный адрес" : "изменить адрес";

    /// <summary>Скрывает поле и сбрасывает адрес на стандартный (пустая строка) — «accounts/update» поймёт как сброс.</summary>
    public RharnessCommand ToggleBaseUrlCommand { get; }

    /// <summary>Свой base URL; пусто — стандартный для провайдера (features 4.2).</summary>
    public string BaseUrl
    {
        get => _baseUrl;
        set => Set(ref _baseUrl, value);
    }

    /// <summary>Ключ; в канале уходит только в create / update, обратно не приходит (features 4.10).</summary>
    public string ApiKey
    {
        get => _apiKey;
        set
        {
            if (Set(ref _apiKey, value))
            {
                OnPropertyChanged(nameof(CanSave));
                SaveCommand?.RaiseCanExecuteChanged(); // кнопка «Сохранить» слушает CanExecuteChanged, не PropertyChanged
            }
        }
    }

    public string? Error
    {
        get => _error;
        internal set => Set(ref _error, value);
    }

    /// <summary>Имя обязательно; ключ — только для нового аккаунта.</summary>
    public bool CanSave => !string.IsNullOrWhiteSpace(Name) && (!IsNew || _apiKey.Trim().Length > 0);

    public RharnessCommand SaveCommand { get; }

    public RharnessCommand CancelCommand { get; }

    internal void Fail(Exception error) => Error = ErrorText.Describe(error);

    internal void ClearError() => Error = null;
}
