using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Карточка аккаунта (features 1.1, 4.9): имя, вид (native: OAuth / ключ из env; apiKey: провайдер + наш ключ), статус,
/// base URL, «проверить», «удалить», «в базу», модели (features 4.3–4.4). Секрета на проводе нет — <see cref="Mask"/>
/// рисует «••••», когда ключ на месте (<see cref="HasKey"/>). Команды вызывают вкладку — она знает канал и базу.
/// </summary>
public sealed class AccountItemViewModel : ViewModelBase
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
        var canListModels = new Func<bool>(() => Kind == AccountKind.ApiKey || Source == AccountSource.Env);
        ValidateCommand = new RharnessCommand(() => tab.ValidateAsync(this), dispatcher: tab.Dispatcher);
        InstallHarnessCommand = new RharnessCommand(() =>
        {
            tab.RequestHarnessInstall(Harness);
            return Task.CompletedTask;
        }, dispatcher: tab.Dispatcher);
        DeleteCommand = new RharnessCommand(() => tab.DeleteAsync(this), () => Kind == AccountKind.ApiKey, dispatcher: tab.Dispatcher);
        EditCommand = new RharnessCommand(() => tab.EditAsync(this), () => Kind == AccountKind.ApiKey, dispatcher: tab.Dispatcher);
        SetDefaultCommand = new RharnessCommand(() => tab.SetDefaultAsync(this, null), dispatcher: tab.Dispatcher);
        LoadModelsCommand = new RharnessCommand(() => tab.LoadModelsAsync(this, refresh: false), canListModels, dispatcher: tab.Dispatcher);
        RefreshModelsCommand = new RharnessCommand(() => tab.LoadModelsAsync(this, refresh: true), canListModels, dispatcher: tab.Dispatcher);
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
                RaiseChanged(nameof(KindText), nameof(Mask), nameof(IsStored), nameof(SourceText));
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
                RaiseChanged(nameof(SourceText), nameof(KindText), nameof(Mask));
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

    /// <summary>Только для apiKey: провайдер ключа.</summary>
    public AccountProvider? Provider
    {
        get => _provider;
        private set
        {
            if (Set(ref _provider, value))
            {
                RaiseChanged(nameof(ProviderText), nameof(SourceText));
            }
        }
    }

    /// <summary>Только для apiKey: свой base URL; null — стандартный для провайдера.</summary>
    public string? BaseUrl
    {
        get => _baseUrl;
        private set
        {
            if (Set(ref _baseUrl, value))
            {
                OnPropertyChanged(nameof(BaseUrlText));
            }
        }
    }

    /// <summary>Ключ на месте (файл секрета есть; сам секрет канал не пересекает).</summary>
    public bool HasKey
    {
        get => _hasKey;
        private set
        {
            if (Set(ref _hasKey, value))
            {
                OnPropertyChanged(nameof(Mask));
            }
        }
    }

    public DateTime? CreatedAt
    {
        get => _createdAt;
        private set => Set(ref _createdAt, value);
    }

    /// <summary>Аккаунт — база своего харнеса (features 4.6).</summary>
    public bool IsDefault
    {
        get => _isDefault;
        internal set
        {
            if (Set(ref _isDefault, value))
            {
                OnPropertyChanged(nameof(IsDefaultText));
            }
        }
    }

    public string IsDefaultText => IsDefault ? "база" : string.Empty;

    /// <summary>Наш именованный аккаунт (accounts/create); native найден detect-ом.</summary>
    public bool IsStored => Kind == AccountKind.ApiKey;

    public static string TitleOf(AccountProvider provider) => provider switch
    {
        AccountProvider.Anthropic => "Anthropic",
        AccountProvider.Zai => "Z.ai",
        AccountProvider.Openai => "OpenAI",
        _ => provider.ToString(),
    };

    /// <summary>«OAuth» (родной конфиг) · «API-ключ» (env или наш аккаунт по ключу).</summary>
    public string KindText => IsStored || Source == AccountSource.Env ? "API-ключ" : "OAuth";

    /// <summary>Вторая подпись карточки: у apiKey — провайдер, у native — откуда найден.</summary>
    public string ProviderText => IsStored ? (Provider is { } provider ? TitleOf(provider) : "ключ") : SourceText;

    public string SourceText => Source switch
    {
        AccountSource.Config => "родной конфиг",
        AccountSource.Env => "переменная окружения",
        _ => Provider is { } provider ? TitleOf(provider) : string.Empty,
    };

    public string BaseUrlText => BaseUrl is null ? "стандартный адрес" : BaseUrl;

    public string StatusText => Status switch
    {
        AccountStatus.Valid => "рабочий",
        AccountStatus.Invalid => "протух",
        AccountStatus.Error => "ошибка проверки",
        _ => "не проверен",
    };

    public string Mask => IsStored ? (HasKey ? "••••" : "нет ключа") : Source == AccountSource.Env ? "••••" : string.Empty;

    public string CheckedText => CheckedAt is { } at ? "проверен " + Formatting.Time(at) : string.Empty;

    /// <summary>Модели провайдера (features 4.3, 4.4): поиск, «показать все», выбор в базу.</summary>
    public AccountModelsViewModel Models { get; }

    public RharnessCommand ValidateCommand { get; }

    public RharnessCommand InstallHarnessCommand { get; }

    public RharnessCommand DeleteCommand { get; }

    public RharnessCommand EditCommand { get; }

    /// <summary>Сделать базой харнеса: аккаунт + выбранная в списке модель (или прежняя база).</summary>
    public RharnessCommand SetDefaultCommand { get; }

    public RharnessCommand LoadModelsCommand { get; }

    public RharnessCommand RefreshModelsCommand { get; }

    /// <summary>Модель из списка — в базу харнеса (параметр — строка списка).</summary>
    public ParameterCommand<ModelItemViewModel> SelectModelCommand { get; }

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
