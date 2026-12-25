using System.Collections.ObjectModel;
using Rharness.Client;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Shell;

/// <summary>
/// Главная «проект › сессии»: сайдбар (группы по папке проекта, live-статусы из событий, счётчики все/ждут), новая
/// сессия (черновик с чипами композера), активная сессия. Строки сайдбара — <see cref="SessionListItemViewModel"/> для всех
/// сессий супервизора; <see cref="SessionViewModel"/> с транскриптом — только для открытых и черновиков (истории в сборке 1 нет).
/// Файлы: тело (это) · ShellViewModel.Sessions (список, новая сессия, открытие) · ShellViewModel.Events (события канала).
/// </summary>
public sealed partial class ShellViewModel : ViewModelBase
{
    private readonly Dictionary<string, ProjectGroupViewModel> _groups = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SessionListItemViewModel> _items = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SessionViewModel> _opened = new(StringComparer.Ordinal);
    private readonly Dictionary<SessionViewModel, SessionListItemViewModel> _owned = new();
    private SessionViewModel? _activeSession;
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
    }

    public ObservableCollection<ProjectGroupViewModel> Projects { get; } = [];

    /// <summary>Открытые сессии и черновики — вкладки/переключатели над транскриптом.</summary>
    public ObservableCollection<SessionViewModel> Sessions { get; } = [];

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
        }
    }

    public bool HasActiveSession => ActiveSession is not null;

    public int TotalCount => _items.Count;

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
    }
}
