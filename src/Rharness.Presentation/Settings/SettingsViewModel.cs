using System.Collections.ObjectModel;
using Rharness.Client;
using Rharness.Presentation.Updates;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Вкладка настроек (features 1–3): заголовок, занятость, ошибка текстом, <see cref="RefreshAsync"/> при открытии.
/// <see cref="Changed"/> — что-то изменилось (нашли аккаунт, проверили, установили) — App перепроверяет «готово» (feature 0.3).
/// </summary>
public abstract class SettingsTabViewModel(string title, IUiDispatcher dispatcher) : ViewModelBase
{
    private bool _isBusy;
    private string? _error;

    public string Title { get; } = title;

    /// <summary>Для команд строк вкладки (аккаунт, харнес): их завершение тоже через UI-поток.</summary>
    internal IUiDispatcher Dispatcher => dispatcher;

    public bool IsBusy
    {
        get => _isBusy;
        protected set => Set(ref _isBusy, value);
    }

    public string? Error
    {
        get => _error;
        protected set => Set(ref _error, value);
    }

    public event Action? Changed;

    public abstract Task RefreshAsync();

    protected void Busy(bool busy) => IsBusy = busy;

    /// <summary>Начало фоновой работы: занятость и сброс ошибки — через диспетчер (Refresh вкладок идёт из пула при подключении).</summary>
    protected void Begin() => dispatcher.Post(() =>
    {
        IsBusy = true;
        Error = null;
    });

    protected void Fail(Exception error) => Error = ErrorText.Describe(error);

    protected void RaiseChanged() => Changed?.Invoke();
}

/// <summary>
/// Настройки: вкладки Общие · Аккаунты · Харнесы · Окружение · О программе. «Харнес не установлен → Установить» рядом с аккаунтом
/// переключает на вкладку харнесов и запускает установку — вкладки не знают друг о друге, связь здесь.
/// </summary>
public sealed class SettingsViewModel : ViewModelBase
{
    private SettingsTabViewModel? _selectedTab;

    /// <param name="settings">Настройки клиента для вкладки «Общие» (режим супервизора); null — в памяти.</param>
    public SettingsViewModel(SupervisorClient client, IUiDispatcher dispatcher, UpdateViewModel? update = null, IClientSettingsStore? settings = null)
    {
        General = new GeneralTabViewModel(settings ?? new MemoryClientSettingsStore(), dispatcher);
        Accounts = new AccountsTabViewModel(client, dispatcher);
        Harnesses = new HarnessesTabViewModel(client, dispatcher);
        Environment = new EnvironmentTabViewModel(client, dispatcher);
        About = new AboutTabViewModel(update, dispatcher);
        Tabs = [General, Accounts, Harnesses, Environment, About];
        _selectedTab = Accounts;

        Accounts.Changed += OnTabChanged;
        Harnesses.Changed += OnTabChanged;
        Accounts.HarnessInstallRequested += harness =>
        {
            SelectedTab = Harnesses;
            _ = Harnesses.InstallAsync(harness);
        };
    }

    public ObservableCollection<SettingsTabViewModel> Tabs { get; }

    /// <summary>Вкладка «Общие» (R0.5b): режим супервизора — настройки клиента, не супервизора.</summary>
    public GeneralTabViewModel General { get; }

    public AccountsTabViewModel Accounts { get; }

    public HarnessesTabViewModel Harnesses { get; }

    public EnvironmentTabViewModel Environment { get; }

    /// <summary>Вкладка «О программе» (версия, обновления) — обновления не зависят от супервизора, вкладка переживает переподключение.</summary>
    public AboutTabViewModel About { get; }

    public SettingsTabViewModel? SelectedTab
    {
        get => _selectedTab;
        set => Set(ref _selectedTab, value);
    }

    /// <summary>В любой вкладке что-то изменилось — App перепроверяет готовность.</summary>
    public event Action? Changed;

    public Task RefreshAsync() => Task.WhenAll(Tabs.Select(tab => tab.RefreshAsync()));

    private void OnTabChanged() => Changed?.Invoke();
}
