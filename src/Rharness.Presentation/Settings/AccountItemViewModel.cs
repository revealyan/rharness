using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Карточка аккаунта (features 1.1): провайдер (харнес), имя, тип, статус, откуда найден, «проверить», «харнес не
/// установлен → Установить». Маска секрета: на проводе её нет (<c>AccountInfo</c> без маски) — для ключа показываем
/// «••••» (? решение дочки: когда провод привезёт маску, подставим), для OAuth — ничего.
/// </summary>
public sealed class AccountItemViewModel : ViewModelBase
{
    private AccountKind _kind;
    private AccountSource? _source;
    private AccountStatus _status;
    private string? _detail;
    private DateTime? _checkedAt;
    private bool _harnessInstalled;

    public AccountItemViewModel(AccountInfo info, AccountsTabViewModel tab)
    {
        Id = info.Id;
        Harness = info.Harness;
        Apply(info);
        ValidateCommand = new RharnessCommand(() => tab.ValidateAsync(this), dispatcher: tab.Dispatcher);
        InstallHarnessCommand = new RharnessCommand(() =>
        {
            tab.RequestHarnessInstall(Harness);
            return Task.CompletedTask;
        }, dispatcher: tab.Dispatcher);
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
                RaiseChanged(nameof(KindText), nameof(Mask));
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
                RaiseChanged(nameof(SourceText), nameof(KindText));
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

    /// <summary>«OAuth» (родной конфиг) · «API-ключ» (env или наш аккаунт по ключу).</summary>
    public string KindText => Kind == AccountKind.ApiKey || Source == AccountSource.Env ? "API-ключ" : "OAuth";

    public string SourceText => Source switch
    {
        AccountSource.Config => "родной конфиг",
        AccountSource.Env => "переменная окружения",
        _ => string.Empty,
    };

    public string StatusText => Status switch
    {
        AccountStatus.Valid => "рабочий",
        AccountStatus.Invalid => "протух",
        AccountStatus.Error => "ошибка проверки",
        _ => "не проверен",
    };

    public string Mask => Kind == AccountKind.ApiKey || Source == AccountSource.Env ? "••••" : string.Empty;

    public string CheckedText => CheckedAt is { } at ? "проверен " + Formatting.Time(at) : string.Empty;

    public RharnessCommand ValidateCommand { get; }

    public RharnessCommand InstallHarnessCommand { get; }

    public void Apply(AccountInfo info)
    {
        Name = info.Name;
        Kind = info.Kind;
        Source = info.Source;
        Status = info.Status;
        Detail = info.Detail;
    }

    public void Apply(AccountsValidateResult validation)
    {
        Status = validation.Status;
        Detail = validation.Detail;
        CheckedAt = validation.CheckedAt;
    }

    public void Fail(Exception error)
    {
        Detail = ErrorText.Describe(error);
        Status = AccountStatus.Unknown;
    }
}
