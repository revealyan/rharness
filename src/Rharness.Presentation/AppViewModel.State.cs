using Rharness.Presentation.Notifications;
using Rharness.Presentation.Settings;
using Rharness.Presentation.Shell;
using Rharness.Presentation.Updates;

namespace Rharness.Presentation;

/// <summary>Состояния корня: соединение, «первый запуск» (баннер), страница, Shell/Settings.</summary>
public sealed partial class AppViewModel
{
    private AppPage _page = AppPage.Home;
    private ConnectionState _connectionState = ConnectionState.Disconnected;
    private string? _connectionError;
    private bool _isConfigured;
    private string? _notConfiguredReason;
    private bool _bannerDismissed;
    private ShellViewModel? _shell;
    private SettingsViewModel? _settings;

    public ConnectionState ConnectionState
    {
        get => _connectionState;
        private set
        {
            if (Set(ref _connectionState, value))
            {
                RaiseChanged(nameof(IsConnected), nameof(ConnectionLost), nameof(ConnectionTitle), nameof(ReconnectLabel));
            }
        }
    }

    /// <summary>Почему не подключились, почему супервизор ушёл или что соединение потеряно — текстом.</summary>
    public string? ConnectionError
    {
        get => _connectionError;
        private set => Set(ref _connectionError, value);
    }

    public bool IsConnected => ConnectionState == ConnectionState.Connected;

    /// <summary>Канал с отдельным супервизором оборвался (R0.5b): «Переподключиться» — к тому же пайпу; сессии, если процесс жив, на месте.</summary>
    public bool ConnectionLost => ConnectionState == ConnectionState.Lost;

    /// <summary>Заголовок карточки на экране соединения.</summary>
    public string ConnectionTitle => ConnectionLost ? "Соединение потеряно" : "Не получилось подключиться";

    /// <summary>Кнопка под текстом карточки.</summary>
    public string ReconnectLabel => ConnectionLost ? "Переподключиться" : "Повторить";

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

    /// <summary>Баннер «ничего не настроено → го в настройки» (feature 0.1): подключены и не готовы.</summary>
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

    /// <summary>Главная (сайдбар, активная сессия); null — не подключены.</summary>
    public ShellViewModel? Shell
    {
        get => _shell;
        private set => Set(ref _shell, value);
    }

    /// <summary>Настройки; null — не подключены.</summary>
    public SettingsViewModel? Settings
    {
        get => _settings;
        private set => Set(ref _settings, value);
    }

    /// <summary>Обновление приложения (features 11.2, 11.3): живёт независимо от супервизора — карточка в сайдбаре и вкладка «О программе».</summary>
    public UpdateViewModel Update { get; }

    /// <summary>Общий тост (features 5.4, R0.4): Esc-возврат сообщения и другие уведомления поверх окна.</summary>
    public ToastViewModel Toast { get; }

    /// <summary>Последний запущенный пересчёт «готово» — тест ждёт его, чтобы не гадать.</summary>
    public Task ReadinessRefresh => _readinessRefresh;
}
