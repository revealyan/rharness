using Rharness.Presentation.Notifications;
using Rharness.Presentation.Settings;
using Rharness.Presentation.Shell;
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
    private readonly IClientSettingsStore _clientSettings;
    private Task _readinessRefresh = Task.CompletedTask;
    private IFolderPicker? _folderPicker;
    private IShellLayoutStore? _layoutStore;

    /// <param name="stamp">Метка ежедневной проверки обновлений; null — в памяти.</param>
    /// <param name="settings">Настройки клиента (автопроверка обновлений, пропущенная версия, режим супервизора — та же запись, что у фабрики); null — в памяти.</param>
    /// <param name="folderPicker">Диалог выбора папки для «+ Проект» (сайдбар, R0.3); null — <see cref="UseDesktopServices"/>, иначе недоступен.</param>
    /// <param name="layoutStore">Хранилище раскладки (свёртка сайдбара); null — <see cref="UseDesktopServices"/>, иначе в памяти.</param>
    public AppViewModel(ISupervisorFactory factory, IUiDispatcher dispatcher, IUpdater? updater = null, IUpdateCheckStamp? stamp = null,
        IClientSettingsStore? settings = null, IFolderPicker? folderPicker = null, IShellLayoutStore? layoutStore = null)
    {
        _factory = factory;
        _dispatcher = dispatcher;
        _clientSettings = settings ?? new MemoryClientSettingsStore();
        _folderPicker = folderPicker;
        _layoutStore = layoutStore;
        Update = new UpdateViewModel(updater ?? new UninstalledUpdater(), dispatcher, () => Shell?.LiveSessionCount ?? 0, stamp ?? new MemoryUpdateCheckStamp(),
            _clientSettings);
        Toast = new ToastViewModel(dispatcher); // R0.4: общие уведомления (Esc-возврат и т. п.)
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

    /// <summary>
    /// R0.11b: «Установить» из чипа «Харнес» черновика (серый «не установлен → Установить») — настройки, вкладка «Харнесы»,
    /// и установка с прогрессом, как по кнопке в вкладке; каталог перечитан на случай, если вкладка ещё не грузилась.
    /// </summary>
    private async Task InstallHarnessAsync(string harness)
    {
        if (_settings is null)
        {
            return;
        }

        await OpenSettings(_settings.Harnesses);
        await _settings.Harnesses.RefreshAsync();
        await _settings.Harnesses.InstallAsync(harness);
    }

    /// <summary>
    /// Сервисы Desktop для сайдбара (R0.3): выбор папки системным диалогом и файл раскладки в каталоге данных. Ставит то,
    /// что не передали конструктору (тесты передают своё — файл не трогается); вызывать до <see cref="ConnectAsync"/>.
    /// ? решение дочки: точка проводки — окно (MainWindow), потому что composition root приложения правит другая задача.
    /// </summary>
    public void UseDesktopServices(IFolderPicker? folderPicker = null, IShellLayoutStore? layoutStore = null)
    {
        _folderPicker ??= folderPicker;
        _layoutStore ??= layoutStore;
    }
}
