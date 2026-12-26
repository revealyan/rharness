using Rharness.Presentation.Settings;
using Rharness.Presentation.Updates;

namespace Rharness.Presentation;

/// <summary>
/// Корень оболочки: соединение с супервизором, «первый запуск» (features 0.1–0.3: баннер «ничего не настроено → го в
/// настройки», пока нет рабочего аккаунта с установленным харнесом), навигация Главная ⇄ Настройки, владеет
/// <see cref="Shell"/> и <see cref="Settings"/> (пересоздаются при переподключении) и <see cref="Update"/> (обновление
/// приложения — независимо от супервизора).
/// Файлы: команды и навигация (это) · .State (состояния, баннер, страница) · .Connection · .Readiness.
/// </summary>
public sealed partial class AppViewModel : ViewModelBase, IAsyncDisposable
{
    private readonly ISupervisorFactory _factory;
    private readonly IUiDispatcher _dispatcher;
    private Task _readinessRefresh = Task.CompletedTask;

    public AppViewModel(ISupervisorFactory factory, IUiDispatcher dispatcher, IUpdater? updater = null, IUpdateCheckStamp? stamp = null, IClientSettingsStore? settings = null)
    {
        _factory = factory;
        _dispatcher = dispatcher;
        Update = new UpdateViewModel(updater ?? new UninstalledUpdater(), dispatcher, () => Shell?.LiveSessionCount ?? 0, stamp ?? new MemoryUpdateCheckStamp(), settings ?? new MemoryClientSettingsStore());
        ConnectCommand = new RharnessCommand(() => ConnectAsync(), dispatcher: dispatcher);
        ReconnectCommand = new RharnessCommand(ReconnectAsync, dispatcher: dispatcher);
        OpenSettingsCommand = new RharnessCommand(OpenSettings, dispatcher: dispatcher);
        GoHomeCommand = new RharnessCommand(GoHome, dispatcher: dispatcher);
        GoToSettingsCommand = new RharnessCommand(() =>
        {
            if (_settings is null)
            {
                return Task.CompletedTask;
            }

            OpenSettings(_settings.Accounts); // баннер: настройки, вкладка Аккаунты
            return Task.CompletedTask;
        }, dispatcher: dispatcher);
        DismissBannerCommand = new RharnessCommand(() =>
        {
            BannerDismissed = true;
            return Task.CompletedTask;
        }, dispatcher: dispatcher);
    }

    /// <summary>Подключиться к супервизору (первый запуск или после ошибки); повторно — ничего.</summary>
    public RharnessCommand ConnectCommand { get; }

    /// <summary>Закрыть текущее соединение и подключиться заново.</summary>
    public RharnessCommand ReconnectCommand { get; }

    public RharnessCommand OpenSettingsCommand { get; }

    public RharnessCommand GoHomeCommand { get; }

    /// <summary>Кнопка баннера: настройки, вкладка Аккаунты.</summary>
    public RharnessCommand GoToSettingsCommand { get; }

    /// <summary>Закрыть баннер и смотреть пустую главную (feature 0.2).</summary>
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

    /// <summary>Настройки, открыв конкретную вкладку.</summary>
    public Task OpenSettings(SettingsTabViewModel tab)
    {
        if (_settings is not null)
        {
            _settings.SelectedTab = tab;
        }

        return OpenSettings();
    }
}
