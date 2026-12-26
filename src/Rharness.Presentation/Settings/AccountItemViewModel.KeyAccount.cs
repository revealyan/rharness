using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Карточка именованного аккаунта по ключу (R0.8a, features 4.9–4.13): провайдер, base URL, ключ на месте, отметка
/// «база», команды удалить / править / в базу / модели (создаются в конструкторе первой части).
/// </summary>
public sealed partial class AccountItemViewModel
{
    /// <summary>Только для apiKey: провайдер ключа.</summary>
    public AccountProvider? Provider
    {
        get => _provider;
        private set
        {
            if (Set(ref _provider, value))
            {
                RaiseChanged(nameof(ProviderText), nameof(SourceText), nameof(SummaryText));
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
                RaiseChanged(nameof(IsDefaultText), nameof(SummaryText));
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

    public RharnessCommand DeleteCommand { get; private set; }

    public RharnessCommand EditCommand { get; private set; }

    /// <summary>Сделать базой харнеса: аккаунт + выбранная в списке модель (или прежняя база).</summary>
    public RharnessCommand SetDefaultCommand { get; private set; }

    public RharnessCommand LoadModelsCommand { get; private set; }

    public RharnessCommand RefreshModelsCommand { get; private set; }

    /// <summary>Модель из списка — в базу харнеса (параметр — строка списка).</summary>
    public ParameterCommand<ModelItemViewModel> SelectModelCommand { get; private set; }
}
