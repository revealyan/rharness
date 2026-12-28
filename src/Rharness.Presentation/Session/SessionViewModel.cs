using Rharness.Client;
using Rharness.Presentation.Status;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Сессия: транскрипт + композер + панели dock + usage + состояние процесса. Черновик (<see cref="IsDraft"/>) — сессия,
/// которую ещё не запускали: чипы композера и есть спека запуска, первая отправка делает <c>session/start</c> с промптом.
/// С R0.5 открытая сессия сначала подгружает историю из <c>session/history</c> (SessionViewModel.History), а закрытую
/// можно продолжить (<see cref="ResumeCommand"/>, SessionViewModel.Resume) и переименовать (SessionViewModel.Rename).
/// События <c>session/event</c> подаются через <see cref="Handle"/> — оболочка уже перебросила их в поток UI.
/// Файлы: тело (это: команды и события) · .Spec (id, имя, спека) · .State (состояние, условия команд) ·
/// .Events / .Lifecycle (события → транскрипт) · .Commands / .Control (отправка, прерывание, перезапуск, закрытие) ·
/// .History · .Resume · .Rename.
/// </summary>
public sealed partial class SessionViewModel : ViewModelBase
{
    private readonly SupervisorClient _client;
    private readonly IUiDispatcher _dispatcher;
    private readonly Dictionary<string, ToolStepItem> _steps = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ApprovalItem> _approvals = new(StringComparer.Ordinal);

    public SessionViewModel(SupervisorClient client, IUiDispatcher dispatcher, IExternalFiles? external = null)
    {
        _client = client;
        _dispatcher = dispatcher;
        Composer = new ComposerViewModel();
        Usage = new UsageViewModel();
        Status = new StatusViewModel(Usage, ModeOf(client), dispatcher); // статус-бар (R0.4)
        Tasks = new TasksViewModel(client, dispatcher, () => SessionId); // стикер «Задачи» (R0.6b)
        InitMode();

        SendCommand = new RharnessCommand(SendAsync, () => CanSend, dispatcher);
        InterruptCommand = new RharnessCommand(InterruptAsync, () => CanInterrupt, dispatcher);
        EditOnTheFlyCommand = new RharnessCommand(EditOnTheFlyAsync, () => CanEditOnTheFly, dispatcher);
        RestartCommand = new RharnessCommand(RestartAsync, () => CanRestart, dispatcher);
        CloseCommand = new RharnessCommand(CloseAsync, dispatcher: dispatcher); // черновик закрывается локально, живая — session/close
        ResumeCommand = new RharnessCommand(ResumeAsync, () => CanResume, dispatcher);
        BeginRenameCommand = new RharnessCommand(() =>
        {
            BeginRename();
            return Task.CompletedTask;
        }, () => CanRename, dispatcher);
        RenameCommand = new RharnessCommand(() => RenameAsync(TitleEditText), () => CanRenameCommit, dispatcher);
        CancelRenameCommand = new RharnessCommand(() =>
        {
            IsRenaming = false;
            return Task.CompletedTask;
        }, () => IsRenaming, dispatcher);
        CancelResumeCommand = new RharnessCommand(() =>
        {
            CancelResume();
            return Task.CompletedTask;
        }, () => CanCancelResume, dispatcher); // «Отмена» в режиме возобновления (R0.3)
        HandoffCommand = new RharnessCommand(() =>
        {
            HandoffRequested?.Invoke(this);
            return Task.CompletedTask;
        }, () => CanHandoff, dispatcher); // «Перенести в новую сессию» (features 7.3, R0.4): перенос делает Shell — новая сессия открывается в сайдбаре
        Composer.TextChanged += _ => SendCommand.RaiseCanExecuteChanged();
        Composer.SpecChanged += _ =>
        {
            SendCommand.RaiseCanExecuteChanged(); // CanSend черновика зависит от харнеса, аккаунта и проекта
            if (IsDraft)
            {
                Panels?.OnProjectPathChanged(); // путь в чипе «Проект» — панели «Файлы»/«Git» перечитывают дерево (при старте композера Panels ещё нет)
            }
        };
        AgentCommands = new AgentCommandsViewModel(client, dispatcher, this); // меню «⋯» (R0.6b) — после команд сессии
        Panels = new SessionPanelsViewModel(client, dispatcher, () => SessionId, () => ProjectDirectory, Usage, AgentCommands, external);
        Panels.Process.RestartCommand = RestartCommand;
    }

    /// <summary>Папка проекта для панелей «Файлы»/«Git» (R0.7b): у черновика — чип «Проект» композера, у запущенной — cwd харнеса.</summary>
    private string? ProjectDirectory => string.IsNullOrEmpty(ProjectPath) ? (Composer.Project.Value.Trim() is { Length: > 0 } draft ? draft : null) : ProjectPath;

    public ComposerViewModel Composer { get; }

    /// <summary>Статус-бар под композером (features 1.23–1.25, R0.4): подключение · лимиты · автокомпакт · контекст.</summary>
    public StatusViewModel Status { get; }

    /// <summary>Панели dock (R0.6b): «Изменения», «Процесс», «Процессы и порты», «Контекст».</summary>
    public SessionPanelsViewModel Panels { get; }

    /// <summary>Стикер «Задачи» над композером (features 3.4): список харнеса из <c>session/tasks</c>.</summary>
    public TasksViewModel Tasks { get; }

    /// <summary>Меню команд сессии «⋯» (features 3.10): Прервать · Переименовать · Продолжить · slash-команды харнеса.</summary>
    public AgentCommandsViewModel AgentCommands { get; }

    public RharnessCommand SendCommand { get; }

    public RharnessCommand InterruptCommand { get; }

    /// <summary>Правка на лету (features 10.2): прервать ход и отправить новый текст.</summary>
    public RharnessCommand EditOnTheFlyCommand { get; }

    /// <summary>Перезапуск (features 5.6): новая сессия с чистым контекстом в том же проекте.</summary>
    public RharnessCommand RestartCommand { get; }

    public RharnessCommand CloseCommand { get; }

    /// <summary>Продолжить закрытую/умершую сессию (features 7.2): режим возобновления; первое сообщение уходит как
    /// <c>session/start</c> с <c>resumeSessionId</c>, транскрипт продолжается.</summary>
    public RharnessCommand ResumeCommand { get; }

    public RharnessCommand BeginRenameCommand { get; }

    public RharnessCommand RenameCommand { get; }

    public RharnessCommand CancelRenameCommand { get; }

    /// <summary>«Перенести в новую сессию» (features 7.3, R0.5c/R0.4): <c>session/handoff</c> — саммари этой сессии становится
    /// первым промптом новой с чистым контекстом; выполняет Shell (<see cref="HandoffRequested"/>), она же открывает новую.</summary>
    public RharnessCommand HandoffCommand { get; }

    /// <summary>Человек попросил перенос (меню «⋯» шапки) — Shell зовёт <c>session/handoff</c> и открывает новую сессию.</summary>
    public event Action<SessionViewModel>? HandoffRequested;

    /// <summary>Сессия получила id (старт черновика, перезапуск, продолжение) — оболочка обновляет строку сайдбара.</summary>
    public event Action<SessionViewModel>? IdentityChanged;

    /// <summary>sessionEnd пришло — оболочка убирает строку, если сессию закрыли.</summary>
    public event Action<SessionViewModel>? Ended;

    /// <summary>Черновик закрыли, не отправив ни одного сообщения (или сессию убрали из открытых).</summary>
    public event Action<SessionViewModel>? Discarded;

    private static TaskCompletionSource NewTurnSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Режим супервизора для статус-бара; клиента нет (тесты режима транскрипта без канала) — child.</summary>
    private static SupervisorMode ModeOf(SupervisorClient? client) => client?.Mode ?? SupervisorMode.Child;
}
