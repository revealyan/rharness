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
        SaveCommand = new RharnessCommand(() => save(this), () => CanSave, dispatcher);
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
        set => Set(ref _selectedProvider, value);
    }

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
