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
/// Файлы: тело (это) · ShellViewModel.Sessions (список, новая сессия, открытие) · ShellViewModel.Events (события канала).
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

    public ShellViewModel(SupervisorClient client, IUiDispatcher dispatcher)
    {
        _client = client;
        _dispatcher = dispatcher;
        NewSessionCommand = new RharnessCommand(() =>
        {
            NewSession();
            return Task.CompletedTask;
        }, dispatcher: dispatcher);
        RefreshCommand = new RharnessCommand(RefreshAsync, dispatcher: dispatcher);
        CloseActiveCommand = new RharnessCommand(() => ActiveSession?.CloseCommand.ExecuteAsync() ?? Task.CompletedTask, () => ActiveSession is not null, dispatcher);
        OpenCommand = new ParameterCommand<SessionListItemViewModel>(item => Open(item));
    }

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

    public int TotalCount => _items.Count;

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

    /// <summary>Что подставить в чипы черновика: установленные харнесы и известные аккаунты (присваивает App после Refresh).</summary>
    public void SetLaunchContext(IReadOnlyList<string> installedHarnesses, IReadOnlyList<AccountInfo> accounts)
    {
        _installedHarnesses = installedHarnesses;
        _accounts = accounts;
    }

    private void Wire(SessionViewModel session)
    {
        session.IdentityChanged += OnIdentityChanged;
        session.Ended += OnSessionEnded;
        session.Discarded += OnSessionDiscarded;
        session.TitleChanged += OnTitleChanged;
    }
}
