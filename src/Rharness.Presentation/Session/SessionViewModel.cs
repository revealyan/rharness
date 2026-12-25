using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Сессия: транскрипт + композер + карточки + usage + состояние процесса. Черновик (<see cref="IsDraft"/>) — сессия,
/// которую ещё не запускали: чипы композера и есть спека запуска, первая отправка делает <c>session/start</c> с промптом.
/// События <c>session/event</c> подаются через <see cref="Handle"/> — оболочка уже перебросила их в поток UI.
/// Файлы: тело и спека (это) · .State (состояние, условия команд) · .Events / .Lifecycle (события → транскрипт) ·
/// .Commands / .Control (отправка, прерывание, перезапуск, закрытие).
/// </summary>
public sealed partial class SessionViewModel : ViewModelBase
{
    private readonly SupervisorClient _client;
    private readonly IUiDispatcher _dispatcher;
    private readonly Dictionary<string, ToolStepItem> _steps = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ApprovalItem> _approvals = new(StringComparer.Ordinal);
    private string? _sessionId;
    private string? _title;
    private string _harness = string.Empty;
    private string _accountId = string.Empty;
    private string _projectPath = string.Empty;
    private string? _model;
    private PermissionMode _permissionMode;
    private string[] _capabilities = [];

    public SessionViewModel(SupervisorClient client, IUiDispatcher dispatcher)
    {
        _client = client;
        _dispatcher = dispatcher;
        Composer = new ComposerViewModel();
        Cards = new CardsViewModel();
        Usage = new UsageViewModel();
        InitMode();

        SendCommand = new RharnessCommand(SendAsync, () => CanSend, dispatcher);
        InterruptCommand = new RharnessCommand(InterruptAsync, () => CanInterrupt, dispatcher);
        EditOnTheFlyCommand = new RharnessCommand(EditOnTheFlyAsync, () => CanEditOnTheFly, dispatcher);
        RestartCommand = new RharnessCommand(RestartAsync, () => CanRestart, dispatcher);
        CloseCommand = new RharnessCommand(CloseAsync, dispatcher: dispatcher); // черновик закрывается локально, живая — session/close
        Composer.TextChanged += _ => SendCommand.RaiseCanExecuteChanged();
        Composer.SpecChanged += _ => SendCommand.RaiseCanExecuteChanged(); // CanSend черновика зависит от харнеса, аккаунта и проекта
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

    /// <summary>
    /// Имя в сайдбаре — авто по первому сообщению человека (features 4.4). Сессии из списка без имени получают
    /// «Сессия · HH:mm» (<see cref="FallbackTitle"/>) — до первого сообщения из оболочки.
    /// </summary>
    public string? Title
    {
        get => _title;
        internal set => Set(ref _title, value);
    }

    private bool _titleIsFallback;

    /// <summary>Имя появилось (первое сообщение) — оболочка обновляет строку сайдбара.</summary>
    public event Action<SessionViewModel>? TitleChanged;

    /// <summary>«Сессия · HH:mm» по времени создания сессии.</summary>
    public static string FallbackTitle(DateTime createdAt) => "Сессия · " + Formatting.Time(createdAt);

    /// <summary>Спека запуска, как она ушла (харнес, аккаунт, проект) и как её понял харнес (модель, права, capabilities).</summary>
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

    public ComposerViewModel Composer { get; }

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
}
