using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>Id, имя и спека сессии: как она ушла (харнес, аккаунт, проект) и как её понял харнес (модель, права, capabilities).</summary>
public sealed partial class SessionViewModel
{
    private string? _sessionId;
    private string? _title;
    private string _harness = string.Empty;
    private string _accountId = string.Empty;
    private string _projectPath = string.Empty;
    private string? _model;
    private PermissionMode _permissionMode;
    private string[] _capabilities = [];

    /// <summary>Id появляется после session/start; смена id (перезапуск, продолжение) — <see cref="IdentityChanged"/>.</summary>
    public string? SessionId
    {
        get => _sessionId;
        private set
        {
            if (Set(ref _sessionId, value))
            {
                OnPropertyChanged(nameof(IsDraft));
                RaiseCommands();
                _ = Tasks.RefreshAsync(); // стикер задач: старт, продолжение, открытие — список у супервизора (R0.6b)
                _ = AgentCommands.RefreshAsync(); // меню команд — по capabilities харнеса
                Panels.OnSessionIdChanged(); // подписка процессов — на новый id
            }
        }
    }

    public bool IsDraft => SessionId is null;

    /// <summary>
    /// Имя в сайдбаре. С R0.5 оно хранится у супервизора (первый промпт, унаследованное при resume, ручное —
    /// <c>session/rename</c>); из списка без имени приходит заглушка (<see cref="FallbackTitle"/>) до первого сообщения.
    /// </summary>
    public string? Title
    {
        get => _title;
        internal set => Set(ref _title, value);
    }

    private bool _titleIsFallback;

    /// <summary>Имя появилось (первое сообщение, rename) — оболочка обновляет строку сайдбара.</summary>
    public event Action<SessionViewModel>? TitleChanged;

    /// <summary>«Сессия · HH:mm» по времени создания сессии.</summary>
    public static string FallbackTitle(DateTime createdAt) => "Сессия · " + Formatting.Time(createdAt);

    /// <summary>Чья это продолжение (наш id сессии, которую продолжили); null — не продолжение.</summary>
    public string? ParentId { get; private set; }

    /// <summary>Чем кончилась закрытая: <c>closed</c> · <c>processExited</c> · <c>error</c>; null — жива.</summary>
    public SessionEndReason? EndReason { get; private set; }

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
        private set
        {
            if (Set(ref _projectPath, value))
            {
                Panels.OnProjectPathChanged(); // панели «Файлы»/«Git» — по новой папке
            }
        }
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
}
