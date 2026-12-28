using System.Collections.ObjectModel;
using Rharness.Client;

namespace Rharness.Presentation.Session.Browser;

/// <summary>
/// Панель «Браузер» (features 3.7, R0.9a): вкладки, адресная строка (Enter — переход), «назад / вперёд / перезагрузить / домой»,
/// домашняя страница <c>about:home</c> — HTML с плитками локальных портов сессии (<c>ports/list</c>). Страницы показывает
/// <see cref="Engine"/>: в окне Windows его подключает <c>BrowserPanelView</c> (WebView2), иначе — заглушка. История — по
/// вкладке (при переключении страница загружается заново). Живёт в <see cref="SessionPanelsViewModel"/> — вкладки своей сессии
/// сохраняются, пока сессия открыта. Активация панели (<see cref="IPanelActivation"/>) — движку «скрыто», порты обновляются.
/// Навигация — <c>BrowserViewModel.Navigation.cs</c>, порты и активация — <c>BrowserViewModel.Ports.cs</c>.
/// </summary>
public sealed partial class BrowserViewModel : ViewModelBase, IPanelActivation
{
    /// <summary>Адрес домашней страницы: в строке как есть, движку отдаётся HTML (<see cref="IBrowserEngine.NavigateToString"/>).</summary>
    public const string HomeUrl = "about:home";

    /// <summary>Максимум вкладок — полоса вкладок в панели не прокручивается.</summary>
    public const int MaxTabs = 12;

    private readonly SupervisorClient _client;
    private readonly IUiDispatcher _dispatcher;
    private readonly Func<string?> _sessionId;
    private IBrowserEngine _engine;
    private string _address = HomeUrl;
    private bool _isVisible;
    private BrowserTabViewModel? _activeTab;

    public BrowserViewModel(SupervisorClient client, IUiDispatcher dispatcher, Func<string?> sessionId, IBrowserEngine? engine = null)
    {
        _client = client;
        _dispatcher = dispatcher;
        _sessionId = sessionId;
        _engine = new StubBrowserEngine();
        NavigateCommand = new RharnessCommand(() => RunAsync(() => Navigate(Address)), () => !string.IsNullOrWhiteSpace(Address), dispatcher);
        GoBackCommand = new RharnessCommand(() => RunAsync(GoBack), () => ActiveTab?.CanGoBack == true, dispatcher);
        GoForwardCommand = new RharnessCommand(() => RunAsync(GoForward), () => ActiveTab?.CanGoForward == true, dispatcher);
        ReloadCommand = new RharnessCommand(() => RunAsync(Reload), () => ActiveTab is not null, dispatcher);
        HomeCommand = new RharnessCommand(() => RunAsync(Home), () => ActiveTab is not null, dispatcher);
        NewTabCommand = new RharnessCommand(() => RunAsync(NewTab), () => Tabs.Count < MaxTabs, dispatcher);
        Tabs.Add(new BrowserTabViewModel(this, HomeUrl));
        ActiveTab = Tabs[0];
        Engine = engine ?? new StubBrowserEngine(); // через сеттер: события движка и первая загрузка (заглушке — только состояние)
    }

    public ObservableCollection<BrowserTabViewModel> Tabs { get; } = [];

    /// <summary>Активная вкладка — её адрес в строке, её страница в движке.</summary>
    public BrowserTabViewModel? ActiveTab
    {
        get => _activeTab;
        private set
        {
            if (Set(ref _activeTab, value))
            {
                foreach (var tab in Tabs)
                {
                    tab.IsActive = ReferenceEquals(tab, value);
                }

                Address = value?.Url ?? HomeUrl;
                RaiseChanged(nameof(CanGoBack), nameof(CanGoForward), nameof(IsHome));
                RefreshCommands();
            }
        }
    }

    /// <summary>Адресная строка: текущий адрес; Enter — переход по введённому (без схемы — https, локальные — http).</summary>
    public string Address
    {
        get => _address;
        set => Set(ref _address, value);
    }

    public bool CanGoBack => ActiveTab?.CanGoBack == true;

    public bool CanGoForward => ActiveTab?.CanGoForward == true;

    /// <summary>Активная вкладка — домашняя страница (панель рисует плитки и заглушкой движка).</summary>
    public bool IsHome => ActiveTab?.IsHome == true;

    public bool IsEngineAvailable => _engine.IsAvailable;

    public string? UnavailableReason => _engine.UnavailableReason;

    public string? UnavailableHelpUrl => _engine.UnavailableHelpUrl;

    public RharnessCommand NavigateCommand { get; }

    public RharnessCommand GoBackCommand { get; }

    public RharnessCommand GoForwardCommand { get; }

    public RharnessCommand ReloadCommand { get; }

    public RharnessCommand HomeCommand { get; }

    public RharnessCommand NewTabCommand { get; }

    /// <summary>
    /// Движок страниц. Вид ставит настоящий при подключении к окну (WebView2) и заглушку при уходе; старый — освобождается.
    /// Новому движку заново грузится активная вкладка (и видимость — <see cref="SetVisible"/>).
    /// </summary>
    public IBrowserEngine Engine
    {
        get => _engine;
        set
        {
            var next = value ?? new StubBrowserEngine();
            if (ReferenceEquals(next, _engine))
            {
                return;
            }

            _engine.StateChanged -= OnEngineStateChanged;
            _engine.Dispose();
            _engine = next;
            next.StateChanged += OnEngineStateChanged;
            RaiseChanged(nameof(IsEngineAvailable), nameof(UnavailableReason), nameof(UnavailableHelpUrl));
            next.SetVisible(_isVisible);
            if (_activeTab is { } tab)
            {
                Show(tab);
            }
        }
    }

    /// <summary>Новая вкладка с домашней страницей — активна.</summary>
    public void NewTab()
    {
        var tab = new BrowserTabViewModel(this, HomeUrl);
        Tabs.Add(tab);
        ActiveTab = tab;
    }

    /// <summary>Закрыть вкладку; активной становится соседняя (правая, иначе левая). Последнюю не закрываем — «✕» панели прячет её.</summary>
    public void Close(BrowserTabViewModel tab)
    {
        var index = Tabs.IndexOf(tab);
        if (index < 0 || Tabs.Count <= 1)
        {
            return;
        }

        Tabs.RemoveAt(index);
        if (ReferenceEquals(_activeTab, tab))
        {
            ActiveTab = Tabs[Math.Min(index, Tabs.Count - 1)];
        }
    }

    /// <summary>Сделать вкладку активной (клик по вкладке): её адрес в строке, страница — в движок.</summary>
    public void Select(BrowserTabViewModel tab)
    {
        if (Tabs.Contains(tab))
        {
            ActiveTab = tab;
            Show(tab);
        }
    }

    internal Task SelectAsync(BrowserTabViewModel tab)
    {
        Select(tab);
        return Task.CompletedTask;
    }

    internal Task CloseAsync(BrowserTabViewModel tab)
    {
        Close(tab);
        return Task.CompletedTask;
    }

    internal Task RunAsync(Action action)
    {
        action();
        return Task.CompletedTask;
    }

    private void RefreshCommands()
    {
        NavigateCommand.RaiseCanExecuteChanged();
        GoBackCommand.RaiseCanExecuteChanged();
        GoForwardCommand.RaiseCanExecuteChanged();
        ReloadCommand.RaiseCanExecuteChanged();
        HomeCommand.RaiseCanExecuteChanged();
        NewTabCommand.RaiseCanExecuteChanged();
    }
}
