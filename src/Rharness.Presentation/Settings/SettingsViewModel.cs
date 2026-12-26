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
/// Настройки: вкладки Общие · Аккаунты · Харнесы · Окружение · MCP · Навыки · Супервизор · О программе («Общие» и «О программе» —
/// настройки клиента, §5; остальные — настройки супервизора, features §4: зависят от машины). «Харнес не установлен → Установить»
/// рядом с аккаунтом переключает на вкладку харнесов и запускает установку; первый заход на MCP спрашивает публичный реестр —
/// вкладки не знают друг о друге, связь здесь.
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
        Mcp = new McpTabViewModel(client, dispatcher);
        Skills = new SkillsTabViewModel(client, dispatcher);
        Supervisor = new SupervisorTabViewModel(client, dispatcher);
        About = new AboutTabViewModel(update, dispatcher);
        Tabs = [General, Accounts, Harnesses, Environment, Mcp, Skills, Supervisor, About];
        _selectedTab = Accounts;

        Accounts.Changed += OnTabChanged;
        Harnesses.Changed += OnTabChanged;
        Mcp.Changed += OnTabChanged;
        Skills.Changed += OnTabChanged;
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

    /// <summary>MCP-серверы: публичный реестр и наши (features 4.32, 4.34).</summary>
    public McpTabViewModel Mcp { get; }

    /// <summary>Навыки: индекс и установленные (features 4.35).</summary>
    public SkillsTabViewModel Skills { get; }

    /// <summary>Супервизор: статус, лог, завершение; блок «Архив и хранение» (features 4.37, 4.39).</summary>
    public SupervisorTabViewModel Supervisor { get; }

    /// <summary>Вкладка «О программе» (версия, обновления) — обновления не зависят от супервизора, вкладка переживает переподключение.</summary>
    public AboutTabViewModel About { get; }

    public SettingsTabViewModel? SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (Set(ref _selectedTab, value))
            {
                OnTabActivated(value);
            }
        }
    }

    /// <summary>Реестр MCP — по первому заходу на вкладку (не при каждом подключении: внешний сервис); навыки — только по запросу
    /// (skills.sh без <c>q</c> отвечает 400 — найдено живьём); супервизор — статус заново.</summary>
    private void OnTabActivated(SettingsTabViewModel? tab)
    {
        if (tab == Mcp)
        {
            _ = Mcp.EnsureRegistryAsync();
        }
        else if (tab == Supervisor)
        {
            _ = Supervisor.RefreshAsync(); // аптайм, живые сессии и статистика — на момент захода
        }
    }

    /// <summary>В любой вкладке что-то изменилось — App перепроверяет готовность.</summary>
    public event Action? Changed;

    public Task RefreshAsync() => Task.WhenAll(Tabs.Select(tab => tab.RefreshAsync()));

    private void OnTabChanged() => Changed?.Invoke();
}
