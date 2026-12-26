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

    public AccountEditorViewModel(AccountItemViewModel? existing, Func<AccountEditorViewModel, Task> save, Action cancel, IUiDispatcher dispatcher)
    {
        _save = save;
        _cancel = cancel;
        IsNew = existing is null;
        ExistingId = existing?.Id;
        _name = existing?.Name ?? string.Empty;
        _selectedProvider = existing?.Provider ?? AccountProvider.Anthropic;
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
