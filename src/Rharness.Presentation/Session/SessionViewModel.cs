using System.Collections.ObjectModel;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Сессия: транскрипт + композер + карточки + usage + состояние процесса. Черновик (<see cref="IsDraft"/>) — сессия,
/// которую ещё не запускали: чипы композера и есть спека запуска, первая отправка делает <c>session/start</c> с промптом.
/// События <c>session/event</c> подаются через <see cref="Handle"/> — оболочка уже перебросила их в поток UI.
/// Файлы: тело (это) · SessionViewModel.Events (события → транскрипт) · SessionViewModel.Commands (отправка, прерывание, перезапуск).
/// </summary>
public sealed partial class SessionViewModel : ViewModelBase
{
    private readonly SupervisorClient _client;
    private readonly IUiDispatcher _dispatcher;
    private readonly Dictionary<string, ToolStepItem> _steps = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ApprovalItem> _approvals = new(StringComparer.Ordinal);
    private string? _sessionId;
    private SessionState _state = SessionState.Idle;
    private bool _isRunning;
    private bool _hasEnded;
    private string? _title;
    private string _harness = string.Empty;
    private string _accountId = string.Empty;
    private string _projectPath = string.Empty;
    private string? _model;
    private PermissionMode _permissionMode;
    private string[] _capabilities = [];
    private DateTime? _lastEventAt;
    private TaskCompletionSource _turnEnded = NewTurnSignal();

    public SessionViewModel(SupervisorClient client, IUiDispatcher dispatcher)
    {
        _client = client;
        _dispatcher = dispatcher;
        Composer = new ComposerViewModel();
        Cards = new CardsViewModel();
        Usage = new UsageViewModel();

        SendCommand = new RharnessCommand(SendAsync, () => CanSend);
        InterruptCommand = new RharnessCommand(InterruptAsync, () => CanInterrupt);
        EditOnTheFlyCommand = new RharnessCommand(EditOnTheFlyAsync, () => CanEditOnTheFly);
        RestartCommand = new RharnessCommand(RestartAsync, () => CanRestart);
        CloseCommand = new RharnessCommand(CloseAsync); // черновик закрывается локально, живая — session/close
        Composer.TextChanged += _ => SendCommand.RaiseCanExecuteChanged();
        Cards.Process.RestartCommand = RestartCommand;
    }

    /// <summary>Id появляется после session/start; смена id (перезапуск) — <see cref="IdentityChanged"/>.</summary>
    public string? SessionId
    {
        get => _sessionId;
        private set
        {
            if (Set(ref _sessionId, value))
            {
                OnPropertyChanged(nameof(IsDraft));
                RaiseCommands();
            }
        }
    }

    public bool IsDraft => SessionId is null;

    /// <summary>Имя в сайдбаре — авто по первому промпту (features 4.4).</summary>
    public string? Title
    {
        get => _title;
        internal set => Set(ref _title, value);
    }

    public string Harness
    {
        get => _harness;
        private set => Set(ref _harness, value);
    }

    public string AccountId
    {
        get => _accountId;
        private set => Set(ref _accountId, value);
    }

    public string ProjectPath
    {
        get => _projectPath;
        private set => Set(ref _projectPath, value);
    }

    public string? Model
    {
        get => _model;
        private set => Set(ref _model, value);
    }

    public PermissionMode PermissionMode
    {
        get => _permissionMode;
        private set => Set(ref _permissionMode, value);
    }

    /// <summary>Capabilities харнеса из init (без <c>usage</c>/<c>thinking</c> UI не рисует то, чего нет).</summary>
    public IReadOnlyList<string> Capabilities
    {
        get => _capabilities;
        private set => Set(ref _capabilities, value.ToArray());
    }

    /// <summary>idle · running (идёт ход) · waiting (ждёт апрув) · exited.</summary>
    public SessionState State
    {
        get => _state;
        private set
        {
            if (Set(ref _state, value))
            {
                RaiseChanged(nameof(StateText));
                RaiseCommands();
            }
        }
    }

    public string StateText => State switch
    {
        SessionState.Running => "работает",
        SessionState.Waiting => "ждёт",
        SessionState.Exited => "упала",
        _ => "готово",
    };

    /// <summary>Ход идёт: от отправки до turnEnd.</summary>
    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (Set(ref _isRunning, value))
            {
                RaiseCommands();
            }
        }
    }

    /// <summary>Пришло sessionEnd — событий больше не будет.</summary>
    public bool HasEnded
    {
        get => _hasEnded;
        private set
        {
            if (Set(ref _hasEnded, value))
            {
                RaiseCommands();
            }
        }
    }

    public DateTime? LastEventAt
    {
        get => _lastEventAt;
        private set => Set(ref _lastEventAt, value);
    }

    public bool CanSend => Composer.CanSend && !HasEnded && State != SessionState.Exited
        && (IsDraft ? Composer.Harness.Selected is not null && Composer.Account.Selected is not null && !string.IsNullOrWhiteSpace(Composer.Project.Value) : true);

    public bool CanInterrupt => !IsDraft && IsRunning;

    public bool CanEditOnTheFly => CanInterrupt && Composer.CanSend;

    public bool CanRestart => !IsDraft;

    public ObservableCollection<TranscriptItem> Transcript { get; } = [];

    public ComposerViewModel Composer { get; }

    public CardsViewModel Cards { get; }

    public UsageViewModel Usage { get; }

    public RharnessCommand SendCommand { get; }

    public RharnessCommand InterruptCommand { get; }

    /// <summary>Правка на лету (features 10.2): прервать ход и отправить новый текст.</summary>
    public RharnessCommand EditOnTheFlyCommand { get; }

    /// <summary>Перезапуск (features 5.6): новая сессия с чистым контекстом в том же проекте.</summary>
    public RharnessCommand RestartCommand { get; }

    public RharnessCommand CloseCommand { get; }

    /// <summary>Сессия получила id (старт черновика или перезапуск) — оболочка обновляет строку сайдбара.</summary>
    public event Action<SessionViewModel>? IdentityChanged;

    /// <summary>sessionEnd пришло — оболочка убирает строку, если сессию закрыли.</summary>
    public event Action<SessionViewModel>? Ended;

    /// <summary>Черновик закрыли, не отправив ни одного сообщения.</summary>
    public event Action<SessionViewModel>? Discarded;

    private static TaskCompletionSource NewTurnSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private void RaiseCommands()
    {
        SendCommand.RaiseCanExecuteChanged();
        InterruptCommand.RaiseCanExecuteChanged();
        EditOnTheFlyCommand.RaiseCanExecuteChanged();
        RestartCommand.RaiseCanExecuteChanged();
    }
}
