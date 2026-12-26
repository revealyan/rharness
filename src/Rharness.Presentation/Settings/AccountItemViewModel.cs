using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Карточка аккаунта (features 1.1, 4.9): имя, вид (native: OAuth / ключ из env; apiKey: провайдер + наш ключ), статус,
/// base URL, «проверить», «удалить», «в базу», модели (features 4.3–4.4). Секрета на проводе нет — <see cref="Mask"/>
/// рисует «••••», когда ключ на месте (<see cref="HasKey"/>). Команды вызывают вкладку — она знает канал и базу.
/// </summary>
public sealed partial class AccountItemViewModel : ViewModelBase
{
    private AccountKind _kind;
    private AccountSource? _source;
    private AccountStatus _status;
    private string? _detail;
    private DateTime? _checkedAt;
    private bool _harnessInstalled;
    private AccountProvider? _provider;
    private string? _baseUrl;
    private bool _hasKey;
    private DateTime? _createdAt;
    private bool _isDefault;

    public AccountItemViewModel(AccountInfo info, AccountsTabViewModel tab)
    {
        Id = info.Id;
        Harness = info.Harness;
        Models = new AccountModelsViewModel();
        Apply(info);
        ValidateCommand = new RharnessCommand(() => tab.ValidateAsync(this), dispatcher: tab.Dispatcher);
        InstallHarnessCommand = new RharnessCommand(() =>
        {
            tab.RequestHarnessInstall(Harness);
            return Task.CompletedTask;
        }, dispatcher: tab.Dispatcher);
        ToggleModelsCommand = new RharnessCommand(async () =>
        {
            AreModelsOpen = !AreModelsOpen;
            if (AreModelsOpen && !Models.HasModels)
            {
                await tab.LoadModelsAsync(this, refresh: false).ConfigureAwait(false); // первый раз — список сам
            }
        }, () => CanListModels, dispatcher: tab.Dispatcher);
        DeleteCommand = new RharnessCommand(() => tab.DeleteAsync(this), () => Kind == AccountKind.ApiKey, dispatcher: tab.Dispatcher);
        EditCommand = new RharnessCommand(() => tab.EditAsync(this), () => Kind == AccountKind.ApiKey, dispatcher: tab.Dispatcher);
        SetDefaultCommand = new RharnessCommand(() => tab.SetDefaultAsync(this, null), dispatcher: tab.Dispatcher);
        LoadModelsCommand = new RharnessCommand(() => tab.LoadModelsAsync(this, refresh: false), () => CanListModels, dispatcher: tab.Dispatcher);
        RefreshModelsCommand = new RharnessCommand(() => tab.LoadModelsAsync(this, refresh: true), () => CanListModels, dispatcher: tab.Dispatcher);
        SelectModelCommand = new ParameterCommand<ModelItemViewModel>(model => _ = tab.SelectModelAsync(this, model));
    }

    public string Id { get; }

    public string Harness { get; }

    private string _name = string.Empty;

    public string Name
    {
        get => _name;
        private set => Set(ref _name, value);
    }

    public AccountKind Kind
    {
        get => _kind;
        private set
        {
            if (Set(ref _kind, value))
            {
                RaiseChanged(nameof(KindText), nameof(Mask), nameof(IsStored), nameof(SourceText), nameof(SummaryText));
            }
        }
    }

    /// <summary>Только для native: родной конфиг или env; у apiKey-аккаунта — null.</summary>
    public AccountSource? Source
    {
        get => _source;
        private set
        {
            if (Set(ref _source, value))
            {
                RaiseChanged(nameof(SourceText), nameof(KindText), nameof(Mask), nameof(SummaryText));
            }
        }
    }

    public AccountStatus Status
    {
        get => _status;
        internal set
        {
            if (Set(ref _status, value))
            {
                OnPropertyChanged(nameof(StatusText));
            }
        }
    }

    public string? Detail
    {
        get => _detail;
        internal set => Set(ref _detail, value);
    }

    public DateTime? CheckedAt
    {
        get => _checkedAt;
        internal set
        {
            if (Set(ref _checkedAt, value))
            {
                OnPropertyChanged(nameof(CheckedText));
            }
        }
    }

    /// <summary>Харнес этого аккаунта установлен — иначе рядом «Установить».</summary>
    public bool HarnessInstalled
    {
        get => _harnessInstalled;
        internal set => Set(ref _harnessInstalled, value);
    }

    public void Apply(AccountInfo info)
    {
        Name = info.Name;
        Kind = info.Kind;
        Source = info.Source;
        Status = info.Status;
        Detail = info.Detail;
        Provider = info.Provider;
        BaseUrl = info.BaseUrl;
        HasKey = info.HasKey ?? false;
        CreatedAt = info.CreatedAt;
    }

    public void Apply(AccountsValidateResult validation)
    {
        Status = validation.Status;
        Detail = validation.Detail;
        CheckedAt = validation.CheckedAt;
    }

    public void Apply(AccountsModelsResult models) => Models.Apply(models, KnownModels.For(Provider));

    public void Fail(Exception error)
    {
        Detail = ErrorText.Describe(error);
        Status = AccountStatus.Unknown;
    }
}
