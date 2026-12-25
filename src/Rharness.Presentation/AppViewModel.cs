using Rharness.Presentation.Settings;
using Rharness.Presentation.Shell;

namespace Rharness.Presentation;

/// <summary>
/// Корень оболочки: соединение с супервизором, «первый запуск» (features 0.1–0.3: баннер «ничего не настроено → го в
/// настройки», пока нет рабочего аккаунта с установленным харнесом), навигация Главная ⇄ Настройки, владеет
/// <see cref="Shell"/> и <see cref="Settings"/> (пересоздаются при переподключении). Соединение — в AppViewModel.Connection.
/// </summary>
public sealed partial class AppViewModel : ViewModelBase, IAsyncDisposable
{
    private readonly ISupervisorFactory _factory;
    private readonly IUiDispatcher _dispatcher;
    private AppPage _page = AppPage.Home;
    private ConnectionState _connectionState = ConnectionState.Disconnected;
    private string? _connectionError;
    private bool _isConfigured;
    private string? _notConfiguredReason;
    private bool _bannerDismissed;
    private ShellViewModel? _shell;
    private SettingsViewModel? _settings;
    private Task _readinessRefresh = Task.CompletedTask;

    public AppViewModel(ISupervisorFactory factory, IUiDispatcher dispatcher)
    {
        _factory = factory;
        _dispatcher = dispatcher;
        ConnectCommand = new RharnessCommand(() => ConnectAsync());
        ReconnectCommand = new RharnessCommand(ReconnectAsync);
        OpenSettingsCommand = new RharnessCommand(OpenSettings);
        GoHomeCommand = new RharnessCommand(GoHome);
        GoToSettingsCommand = new RharnessCommand(() =>
        {
            if (_settings is null)
            {
                return Task.CompletedTask;
            }

            OpenSettings(_settings.Accounts); // баннер: настройки, вкладка Аккаунты
            return Task.CompletedTask;
        });
        DismissBannerCommand = new RharnessCommand(() =>
        {
            BannerDismissed = true;
            return Task.CompletedTask;
        });
    }

    public ConnectionState ConnectionState
    {
        get => _connectionState;
        private set
        {
            if (Set(ref _connectionState, value))
            {
                OnPropertyChanged(nameof(IsConnected));
            }
        }
    }

    public string? ConnectionError
    {
        get => _connectionError;
        private set => Set(ref _connectionError, value);
    }

    public bool IsConnected => ConnectionState == ConnectionState.Connected;

    /// <summary>«Готово» = есть рабочий аккаунт и харнес для него установлен (feature 0.3).</summary>
    public bool IsConfigured
    {
        get => _isConfigured;
        private set
        {
            if (Set(ref _isConfigured, value))
            {
                RaiseChanged(nameof(ShowFirstRunBanner), nameof(FirstRunMessage));
            }
        }
    }

    /// <summary>Почему не готово: «нет аккаунта» · «нет рабочего аккаунта» · «харнес не установлен».</summary>
    public string? NotConfiguredReason
    {
        get => _notConfiguredReason;
        private set
        {
            if (Set(ref _notConfiguredReason, value))
            {
                OnPropertyChanged(nameof(FirstRunMessage));
            }
        }
    }

    /// <summary>Баннер закрыли руками — главную можно смотреть пустой (feature 0.2).</summary>
    public bool BannerDismissed
    {
        get => _bannerDismissed;
        private set
        {
            if (Set(ref _bannerDismissed, value))
            {
                OnPropertyChanged(nameof(ShowFirstRunBanner));
            }
        }
    }

    public bool ShowFirstRunBanner => IsConnected && !IsConfigured && !BannerDismissed;

    public string FirstRunMessage => NotConfiguredReason is { } reason ? $"Ничего не настроено: {reason}." : "Ничего не настроено.";

    public AppPage Page
    {
        get => _page;
        private set
        {
            if (Set(ref _page, value))
            {
                RaiseChanged(nameof(IsOnHome), nameof(IsOnSettings));
            }
        }
    }

    public bool IsOnHome => Page == AppPage.Home;

    public bool IsOnSettings => Page == AppPage.Settings;

    public ShellViewModel? Shell
    {
        get => _shell;
        private set => Set(ref _shell, value);
    }

    public SettingsViewModel? Settings
    {
        get => _settings;
        private set => Set(ref _settings, value);
    }

    /// <summary>Последний запущенный пересчёт «готово» — тест ждёт его, чтобы не гадать.</summary>
    public Task ReadinessRefresh => _readinessRefresh;

    public RharnessCommand ConnectCommand { get; }

    public RharnessCommand ReconnectCommand { get; }

    public RharnessCommand OpenSettingsCommand { get; }

    public RharnessCommand GoHomeCommand { get; }

    /// <summary>Кнопка баннера: настройки, вкладка Аккаунты.</summary>
    public RharnessCommand GoToSettingsCommand { get; }

    public RharnessCommand DismissBannerCommand { get; }

    public Task GoHome()
    {
        Page = AppPage.Home;
        return Task.CompletedTask;
    }

    public Task OpenSettings()
    {
        Page = AppPage.Settings;
        return Task.CompletedTask;
    }

    public Task OpenSettings(SettingsTabViewModel tab)
    {
        if (_settings is not null)
        {
            _settings.SelectedTab = tab;
        }

        return OpenSettings();
    }
}
