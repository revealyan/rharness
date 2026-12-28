using System.Collections.ObjectModel;
using Rharness.Client;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Shell;

/// <summary>
/// Главная «проект › сессии»: сайдбар (группы по папке проекта, live-статусы из событий, счётчики все/ждут), новая
/// сессия (черновик с чипами композера), активная сессия. Строки сайдбара — <see cref="SessionListItemViewModel"/> для всех
/// сессий супервизора, живых и закрытых из хранилища (R0.5); <see cref="SessionViewModel"/> с транскриптом — только для
/// открытых и черновиков; при открытии транскрипт подгружается из <c>session/history</c>.
/// Правая колонка — <see cref="Dock"/> (DockViewModel). Файлы: тело (это) · ShellViewModel.Sessions (список, новая сессия, открытие) · ShellViewModel.Events (события канала).
/// </summary>
public sealed partial class ShellViewModel : ViewModelBase
{
    private readonly Dictionary<string, ProjectGroupViewModel> _groups = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SessionListItemViewModel> _items = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SessionViewModel> _opened = new(StringComparer.Ordinal);
    private readonly Dictionary<SessionViewModel, SessionListItemViewModel> _owned = new();
    private SessionViewModel? _activeSession;
    private SessionListItemViewModel? _selectedSession;
    private string? _error;
    private bool _isLoading;
    private IReadOnlyList<string> _installedHarnesses = [];
    private IReadOnlyList<AccountInfo> _accounts = [];

    /// <param name="folderPicker">Диалог выбора папки для «+ Проект» (R0.3); null — кнопка ничего не делает (тесты).</param>
    /// <param name="layout">Хранилище раскладки (свёртка сайдбара); null — в памяти.</param>
    public ShellViewModel(SupervisorClient client, IUiDispatcher dispatcher, IFolderPicker? folderPicker = null, IShellLayoutStore? layout = null)
    {
        _client = client;
        _dispatcher = dispatcher;
        _folderPicker = folderPicker ?? NullFolderPicker.None;
        Layout = new ShellLayoutSettings(layout);
        Dock = new DockViewModel(Layout); // правая колонка: порядок и состояние панелей — та же раскладка (R0.6b)
        Remote = CreateRemote(client, dispatcher); // R0.10b: Remote control — по capability remote.control
        Machines = new MachineTabsViewModel(client.Supervisor); // handshake уже сделан — имя машины известно
        NewSessionCommand = new RharnessCommand(() =>
        {
            NewSession();
            return Task.CompletedTask;
        }, dispatcher: dispatcher);
        RefreshCommand = new RharnessCommand(RefreshAsync, dispatcher: dispatcher);
        CloseActiveCommand = new RharnessCommand(() => ActiveSession?.CloseCommand.ExecuteAsync() ?? Task.CompletedTask, () => ActiveSession is not null, dispatcher);
        OpenCommand = new ParameterCommand<SessionListItemViewModel>(item => Open(item));
        InitSidebarCommands();
        InitHandoffCommand(); // R0.4: «Перенести в новую сессию» в меню строки
        InitImport(); // R0.4: «Импорт» внизу сайдбара
    }

    /// <summary>Группы сайдбара: проекты (созданные вручную, с именем) и «прочие папки»; пустой проект без сессий тоже здесь.
    /// Порядок — последние сверху (Touch). Архивные строки — в <see cref="Archive"/>.</summary>
    public ObservableCollection<ProjectGroupViewModel> Projects { get; } = [];

    /// <summary>Открытые сессии и черновики — вкладки/переключатели над транскриптом.</summary>
    public ObservableCollection<SessionViewModel> Sessions { get; } = [];

    /// <summary>
    /// Активная сессия; строка сайдбара для неё — <see cref="SelectedSession"/> (у черновика строки нет).
    /// </summary>
    public SessionViewModel? ActiveSession
    {
        get => _activeSession;
        private set
        {
            if (Set(ref _activeSession, value))
            {
                OnPropertyChanged(nameof(HasActiveSession));
                CloseActiveCommand.RaiseCanExecuteChanged();
                Dock.Attach(value?.Panels); // содержимое колонки — панели активной сессии
            }

            // строка пересчитывается даже при той же ссылке: черновик получил id (IdentityChanged) — строка появилась
            var row = value?.SessionId is { } id ? _items.GetValueOrDefault(id) : null;
            if (!ReferenceEquals(row, _selectedSession))
            {
                _selectedSession = row;
                OnPropertyChanged(nameof(SelectedSession));
            }
        }
    }

    /// <summary>
    /// Выбранная строка сайдбара — двусторонний выбор: программа открыла сессию — строка подсвечена; человек выбрал
    /// строку (биндинг SelectedItem или <see cref="OpenCommand"/>) — сессия открывается. null (черновик, ничего) из UI не ставится.
    /// </summary>
    public SessionListItemViewModel? SelectedSession
    {
        get => _selectedSession;
        set
        {
            if (value is not null && !ReferenceEquals(value, _selectedSession))
            {
                Open(value);
            }
        }
    }

    public bool HasActiveSession => ActiveSession is not null;

    /// <summary>Правая колонка dock (R0.6b): панели, их порядок, видимость, «закреплено», меню «+».</summary>
    public DockViewModel Dock { get; }

    public int TotalCount => _items.Values.Count(item => !item.IsArchived);

    /// <summary>Есть живые сессии — умрут при перезапуске супервизора (обновление приложения, features 11.3); закрытые строки истории переживают.</summary>
    public bool HasLiveSessions => _items.Values.Any(item => item.IsLive);

    /// <summary>Сколько живых сессий — в вопросе перед обновлением («Живых сессий: N — при обновлении они будут закрыты», features 5.5).</summary>
    public int LiveSessionCount => _items.Values.Count(item => item.IsLive);

    public int WaitingCount => _items.Values.Count(item => item.NeedsAttention);

    public string CountersText => $"Все: {TotalCount} · Ждут: {WaitingCount}";

    public string? Error
    {
        get => _error;
        private set => Set(ref _error, value);
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set => Set(ref _isLoading, value);
    }

    public RharnessCommand NewSessionCommand { get; }

    /// <summary>Открыть строку сайдбара (параметр — строка) — для биндинга кнопки строки.</summary>
    public ParameterCommand<SessionListItemViewModel> OpenCommand { get; }

    public RharnessCommand RefreshCommand { get; }

    /// <summary>Закрыть активную сессию (черновик — просто убрать).</summary>
    public RharnessCommand CloseActiveCommand { get; }

    private void Wire(SessionViewModel session)
    {
        session.IdentityChanged += OnIdentityChanged;
        session.Ended += OnSessionEnded;
        session.Discarded += OnSessionDiscarded;
        session.TitleChanged += OnTitleChanged;
        session.ResumeCancelled += OnResumeCancelled;
        session.MessageReturned += OnMessageReturned; // R0.4: Esc-возврат → тост
        session.HandoffRequested += OnHandoffRequested; // R0.4: «Перенести в новую сессию» из меню «⋯»
    }

    /// <summary>Уведомление для человека (текст тоста) — App показывает его общим тостом (features 5.4, R0.4).</summary>
    public event Action<string>? Notification;
}
